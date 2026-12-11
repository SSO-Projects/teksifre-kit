# @teksifre/client

> Bu dosya `paketler/node/teksifre-client/README.md` kopyasıdır (scripts/referanslari-esitle.mjs). Elle düzenlemeyin.

## Kurulum (kit Release'inden)

```bash
npm install https://github.com/SSO-Projects/teksifre-kit/releases/download/v0.4.0/teksifre-client-0.2.0.tgz
```

Node.js uygulamalarını (Next.js, NestJS, Express ...) TekSifre'ye bağlayan paket. Kullanan projeler: **İŞKUR**, **ÇAP/Yandal**.

Paket şunları sizin yerinize yapar:

- Giriş: TekSifre'ye yönlendirme ve dönüşün doğrulanması (Authorization Code + PKCE, state, nonce, ID token imzası, userinfo)
- TekSifre rol dizisini okuma ve uygulama rollerine eşleme
- Çıkış adresi (TekSifre'den de çıkış)
- **Back-channel logout**: imzalı `logout_token` doğrulaması, yeniden oynatma engeli, iptal listesi
- Başka bir sunucudan gelen ID token'ı doğrulama (web ve API ayrı çalışıyorsa)
- next-auth v4 için hazır sağlayıcı

Oturumu nerede tuttuğunuza karışmaz: kendi veritabanı oturumunuz, şifreli çerez ya da next-auth olabilir.

## 1. Projeye ekleme

Paket, TekSifre kitinin Releases sayfasında `.tgz` olarak yayınlanır:

```bash
npm install https://github.com/SSO-Projects/teksifre-kit/releases/download/v0.4.0/teksifre-client-0.2.0.tgz
```

Node 20+ gerekir. Bağımlılıklar: `openid-client`, `jose`.

## 2. İstemciyi oluşturma

```ts
// lib/teksifre.ts
import { createTekSifreClient } from '@teksifre/client';

export const teksifre = createTekSifreClient({
  issuer: process.env.TEKSIFRE_ISSUER ?? 'http://localhost:5000',
  clientId: 'iskur-otomasyonu',
  clientSecret: process.env.TEKSIFRE_CLIENT_SECRET,        // .env'de; koda yazmayın
  redirectUri: 'http://localhost:5220/api/auth/callback',
  postLogoutRedirectUri: 'http://localhost:5220/',
  roleMap: {
    STUDENT: ['Ogrenci'],
    DEPARTMENT_HEAD: ['BolumBaskani'],
    ADMIN: ['IskurYoneticisi'],
  },
});
```

`roleMap`, **uygulama rolü → bu rolü veren TekSifre rolleri** biçimindedir; listedeki herhangi biri yeterlidir.
`user.appRoles` buna göre dolar, `user.roles` TekSifre rollerinin kendisidir. Birden fazla rol olabilir.

`roleMap` yalnızca TekSifre'de duran roller içindir (`kurallar.md` §2): kullanıcı türü, `BolumBaskani` ve otomasyonun
yönetici rolü. Uygulamanın veritabanında duran roller `roleMap`'e yazılmaz; uygulama onları kendi tablosundan,
her istekte okur. Yetki kararını `user.roles` (TekSifre rolleri) üzerinden değil, `user.appRoles` ve kendi tablonuz
üzerinden verin.

## 3. Next.js (App Router) — İŞKUR

Uygulamanın kendi `Session` tablosu kalır; yalnızca parola denetimi yerine TekSifre gelir.

```ts
// app/api/auth/login/route.ts
import { cookies } from 'next/headers';
import { redirect } from 'next/navigation';
import { sealValue } from '@teksifre/client';
import { teksifre } from '@/lib/teksifre';

export async function GET(request: Request) {
  const returnTo = new URL(request.url).searchParams.get('returnTo') ?? '/';
  const { url, pending } = await teksifre.beginLogin({ returnTo });
  (await cookies()).set('teksifre.giris', await sealValue(pending, process.env.SESSION_SECRET!), {
    httpOnly: true, sameSite: 'lax', path: '/', maxAge: 600,
  });
  redirect(url);
}
```

```ts
// app/api/auth/callback/route.ts
import { cookies } from 'next/headers';
import { redirect } from 'next/navigation';
import { unsealValue } from '@teksifre/client';
import { teksifre } from '@/lib/teksifre';

export async function GET(request: Request) {
  const jar = await cookies();
  const pending = await unsealValue(jar.get('teksifre.giris')?.value, process.env.SESSION_SECRET!);
  jar.delete('teksifre.giris');

  const login = await teksifre.completeLogin(request.url, pending);
  // login.user: { sub, sid, name, title, email, studentNo, personnelNo, department, roles, appRoles, displayName }

  const user = await prisma.user.upsert({ where: { externalSubject: login.user.sub! }, /* ... */ });
  await createSession(user.id, { sid: login.user.sid, idToken: login.idToken, loginAt: login.loginAt });
  redirect(login.returnTo);
}
```

```ts
// app/api/auth/backchannel-logout/route.ts — bu adresi tarayıcı değil TekSifre sunucusu çağırır
import { teksifre } from '@/lib/teksifre';
export const POST = (request: Request) => teksifre.backChannelLogoutResponse(request);
```

Oturum her okunduğunda (ör. `getSession()` içinde) kapatılıp kapatılmadığını sorun:

```ts
if (!(await teksifre.isSessionActive({ sid: session.sid, sub: session.sub, loginAt: session.loginAt }))) {
  await deleteSession(session.id);
  return null;
}
```

Çıkış:

```ts
// app/api/auth/logout/route.ts (POST)
const session = await getSession();
await deleteSession(session.id);
redirect(await teksifre.buildLogoutUrl({ idToken: session.idToken }));
```

> Oturumları zaten veritabanında tutuyorsanız, back-channel bildiriminde oturumu doğrudan silmek de mümkündür:
> `const { sid, sub } = await teksifre.handleBackChannelLogout(token)` ve ardından `prisma.session.deleteMany({ where: { sid } })`.

## 4. next-auth + ayrı API — ÇAP/Yandal

Web (next-auth):

```ts
import { nextAuthProvider } from '@teksifre/client';

export const authOptions = {
  providers: [nextAuthProvider({
    issuer: process.env.TEKSIFRE_ISSUER,
    clientId: 'cap-yandal',
    clientSecret: process.env.TEKSIFRE_CLIENT_SECRET,
    roleMap: { COORDINATOR: ['CapYdpKoordinatoru'], STUDENT: ['Ogrenci'], HEAD: ['BolumBaskani'] },
  })],
  callbacks: {
    async jwt({ token, user, account }) {
      if (user) token.teksifre = user.teksifre;          // roller, sid, unvan ...
      if (account?.id_token) token.idToken = account.id_token;
      return token;
    },
    async session({ session, token }) {
      session.teksifre = token.teksifre;
      return session;
    },
  },
};
```

next-auth'un dönüş adresi `http://localhost:<web portu>/api/auth/callback/teksifre` olur; TekSifre'ye bu kaydedilir.

API (NestJS) web'in gönderdiği ID token'ı doğrulayıp kendi oturumunu açar:

```ts
const teksifre = createTekSifreClient({ issuer, clientId: 'cap-yandal', revocationStore: redisStore });
const user = await teksifre.verifyIdToken(idTokenFromWeb);   // imza, iss, aud, exp denetlenir
// user.sid'i kendi oturum belirtecine yazın; her istekte teksifre.isSessionActive({ sid, sub, loginAt }) sorun.
```

Back-channel logout API'de karşılanır (`POST /auth/backchannel-logout`):

```ts
@Post('backchannel-logout')
@HttpCode(200)
async backchannel(@Body('logout_token') token: string) {
  try { await this.teksifre.handleBackChannelLogout(token); }
  catch (e) { if (e instanceof LogoutTokenError) throw new BadRequestException(e.message); throw e; }
}
```

## 5. Birden çok sunucu / sunucusuz ortam: Redis iptal listesi

Varsayılan iptal listesi süreç belleğindedir. Vercel, Render veya birden çok sunucuda aynı arayüzle ortak bir depo verin:

```ts
const H = 9 * 3600;
const redisStore = {
  async revokeSession(sid) { await redis.set(`teksifre:sid:${sid}`, '1', { EX: H }); },
  async revokeSubject(sub, at = Date.now()) { await redis.set(`teksifre:sub:${sub}`, String(at), { EX: H }); },
  async isRevoked({ sid, sub, loginAt }) {
    if (sid && (await redis.exists(`teksifre:sid:${sid}`))) return true;
    const at = sub ? await redis.get(`teksifre:sub:${sub}`) : null;
    return at !== null && (loginAt == null || loginAt <= Number(at));
  },
  async registerTokenId(jti, expiresAtMs) {
    return (await redis.set(`teksifre:jti:${jti}`, '1', { NX: true, PX: Math.max(expiresAtMs - Date.now(), 0) + 600_000 })) === 'OK';
  },
};
```

## 6. API özeti

| İşlev | Ne yapar |
|---|---|
| `beginLogin({ returnTo })` | `{ url, pending }`: kullanıcıyı `url`'e gönderin, `pending`'i saklayın |
| `completeLogin(url, pending)` | Dönüşü doğrular → `{ user, idToken, loginAt, expiresAt, returnTo }` |
| `buildLogoutUrl({ idToken })` | TekSifre çıkış adresi |
| `backChannelLogoutResponse(request)` | Web standardı `Request` → `Response` (200 / 400) |
| `handleBackChannelLogout(token)` | Doğrula + iptal listesine yaz → `{ sid, sub }` |
| `isSessionActive({ sid, sub, loginAt })` | Kapatılmamış ve 8 saati dolmamış mı |
| `verifyIdToken(idToken)` | Başka sunucudan gelen ID token → kullanıcı |
| `roleQueryResponse(request, resolve)` | TekSifre ana ekranının rol sorgusunu yanıtlar (aşağıya bakın) |
| `sealValue` / `unsealValue` | Kısa ömürlü değerleri şifreli çerezde taşımak için |
| `nextAuthProvider(options)` | next-auth v4 sağlayıcısı |

Hatalar `TekSifreError` (`code`: `login_expired`, `access_denied`, `id_token_invalid`, `session_revoked`, `config` ...)
ya da `LogoutTokenError` olarak fırlatılır.

### Rol sorgusu: TekSifre ana ekranında uygulamadaki rol

Roller uygulamada durur; TekSifre ana ekranı kullanıcının sizdeki rolünü göstermek için uygulamanıza sorar.
TekSifre kaydına rol sorgu adresini (`teksifre-istemci.json`: `rolSorguAdresi`) yazın ve o adreste şunu çalıştırın:

```js
// app/api/auth/roles/route.js
export const POST = (request) => teksifre.roleQueryResponse(request, async (sub) => {
  const user = await db.user.findUnique({ where: { externalSubject: sub }, include: { roles: true } });
  if (!user) return undefined;            // bilinmiyor: kart rol bilgisi olmadan gösterilir
  if (!user.isActive) return null;        // kaydı yok: kart gösterilmez
  return user.roles.map((r) => r.label);  // görünen adlar: "Yönetici", "Danışman"
});
```

Paket imzalı isteği kendisi doğrular (yalnızca TekSifre'nin bu uygulama için imzaladığı `role-query+jwt` kabul edilir).
Yalnızca gösterim içindir; yetki denetiminiz aynen kalır.

## 7. Bilinmesi gerekenler

- `department` bölümün **adıdır** ("Bilgisayar Mühendisliği"), kodu değil.
- `title` (unvan) rol değildir; ekranda `displayName` (unvan + ad) kullanın.
- Güvenlik başlığınızda (CSP) `form-action 'self'` varsa TekSifre'ye yönlendirme engellenir; TekSifre adresini ekleyin.
- Telefonun ya da canlı sunucunun (Vercel, Render) erişebilmesi için TekSifre'nin herkese açık HTTPS bir adreste çalışması gerekir.
