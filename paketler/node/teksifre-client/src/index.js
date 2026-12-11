// @teksifre/client — Node.js / Next.js / NestJS uygulamalarını TekSifre'ye (OpenID Connect) bağlar.
// Protokol işi standart kitaplıklara bırakılır: "openid-client" (yetkilendirme kodu + PKCE, userinfo, çıkış adresi)
// ve "jose" (JWKS ile imza doğrulama, şifreli çerez değeri). Çatıdan bağımsızdır: Express, Next.js route handler,
// NestJS denetleyicisi veya next-auth ile kullanılabilir.
import { createHash } from 'node:crypto';
import * as oidc from 'openid-client';
import { createRemoteJWKSet, EncryptJWT, jwtDecrypt, jwtVerify } from 'jose';

export const TekSifreRoles = Object.freeze({
  Ogrenci: 'Ogrenci',
  AkademikPersonel: 'AkademikPersonel',
  IdariPersonel: 'IdariPersonel',
  SistemYoneticisi: 'SistemYoneticisi',
});

export const DEFAULT_SCOPE = 'openid profile email roles kurum';
export const BACKCHANNEL_LOGOUT_EVENT = 'http://schemas.openid.net/event/backchannel-logout';

const EIGHT_HOURS_SECONDS = 8 * 60 * 60;
const LOGIN_TIMEOUT_MS = 10 * 60 * 1000;
const CLOCK_TOLERANCE_SECONDS = 30;

/** Paketin fırlattığı hatalar. `code` makine tarafından okunur (ör. ekranda uygun iletiyi seçmek için). */
export class TekSifreError extends Error {
  constructor(code, message) {
    super(message);
    this.name = 'TekSifreError';
    this.code = code;
  }
}

export const ROLE_QUERY_TOKEN_TYPE = 'role-query+jwt';
export const ROLE_QUERY_AUDIENCE_PREFIX = 'urn:teksifre:rol-sorgusu:';

/** Geçersiz role_query_token (TekSifre rol sorgusu). Yanıt 400 olmalıdır. */
export class RoleQueryTokenError extends TekSifreError {
  constructor(message) {
    super('role_query_token_invalid', message);
    this.name = 'RoleQueryTokenError';
  }
}

/** Geçersiz logout_token (Back-Channel Logout 1.0 §2.6). Yanıt 400 olmalıdır. */
export class LogoutTokenError extends TekSifreError {
  constructor(message) {
    super('logout_token_invalid', message);
    this.name = 'LogoutTokenError';
  }
}

function isLoopback(hostname) {
  return hostname === 'localhost' || hostname === '127.0.0.1' || hostname === '[::1]';
}

function normalizeIssuer(value) {
  const issuer = String(value ?? '').trim().replace(/\/+$/, '');
  let url;
  try {
    url = new URL(issuer);
  } catch {
    throw new TekSifreError('config', `TekSifre adresi (issuer) geçerli bir adres değil: ${issuer}`);
  }
  if (url.protocol !== 'https:' && !(url.protocol === 'http:' && isLoopback(url.hostname))) {
    throw new TekSifreError('config', `TekSifre adresi https olmalıdır (http yalnızca localhost için kabul edilir): ${issuer}`);
  }
  return issuer;
}

/** Açık yönlendirmeyi önler: yalnızca bu sitedeki yollar ("/..." ama "//" veya "/\" değil). */
export function safeReturnTo(value, fallback = '/') {
  if (typeof value !== 'string' || !value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) {
    return fallback;
  }
  // eslint-disable-next-line no-control-regex
  return /[\u0000-\u001f\u007f]/.test(value) ? fallback : value;
}

/**
 * TekSifre rollerinden uygulama rollerini türetir. Bir uygulama rolü, listesindeki TekSifre rollerinden
 * HERHANGİ birine sahip kullanıcıya verilir. Ör. { Admin: ['IskurYoneticisi'], Student: ['Ogrenci'] }.
 */
export function mapRoles(roles, roleMap = {}) {
  const have = new Set(roles ?? []);
  return Object.entries(roleMap ?? {})
    .filter(([, sources]) => Array.isArray(sources) && sources.some((role) => have.has(role)))
    .map(([appRole]) => appRole)
    .sort();
}

function text(value) {
  return typeof value === 'string' && value.length > 0 ? value : null;
}

/** ID token / userinfo claim'lerinden kullanıcı nesnesi. `department` bölümün ADIdır; `title` (unvan) rol değildir. */
export function userFromClaims(claims, roleMap = {}) {
  const raw = claims?.role;
  const roles = Array.isArray(raw) ? raw.filter((r) => typeof r === 'string' && r) : typeof raw === 'string' && raw ? [raw] : [];
  const name = text(claims?.name) ?? text(claims?.preferred_username) ?? text(claims?.sub);
  const title = text(claims?.title);
  return {
    sub: text(claims?.sub),
    sid: text(claims?.sid),
    name,
    givenName: text(claims?.given_name),
    familyName: text(claims?.family_name),
    username: text(claims?.preferred_username),
    email: text(claims?.email),
    emailVerified: claims?.email_verified === true,
    title,
    userType: text(claims?.user_type),
    studentNo: text(claims?.student_no),
    personnelNo: text(claims?.personnel_no),
    department: text(claims?.department),
    roles: [...new Set(roles)],
    appRoles: mapRoles(roles, roleMap),
    displayName: [title, name].filter(Boolean).join(' '),
  };
}

/**
 * Bellek içi iptal listesi (tek süreç). Birden çok sunucu / sunucusuz ortamda (Vercel, Render ...) aynı arayüzle
 * Redis gibi ortak bir depoya yazan bir nesne verin (README'de örnek var).
 */
export function createMemoryRevocationStore({ retentionMs = (EIGHT_HOURS_SECONDS + 3600) * 1000 } = {}) {
  const sessions = new Map();
  const subjects = new Map();
  const tokenIds = new Map();
  let lastSweep = 0;

  function sweep() {
    const now = Date.now();
    if (now - lastSweep < 5 * 60 * 1000) return;
    lastSweep = now;
    for (const [key, at] of sessions) if (now - at > retentionMs) sessions.delete(key);
    for (const [key, at] of subjects) if (now - at > retentionMs) subjects.delete(key);
    for (const [key, expiresAt] of tokenIds) if (now - expiresAt > 10 * 60 * 1000) tokenIds.delete(key);
  }

  return {
    async revokeSession(sid) {
      sweep();
      sessions.set(sid, Date.now());
    },
    async revokeSubject(sub, at = Date.now()) {
      sweep();
      subjects.set(sub, at);
    },
    async isRevoked({ sid, sub, loginAt } = {}) {
      if (sid && sessions.has(sid)) return true;
      if (!sub || !subjects.has(sub)) return false;
      // Kullanıcı düzeyindeki iptal yalnızca iptalden ÖNCE açılmış oturumları kapsar.
      return loginAt == null || loginAt <= subjects.get(sub);
    },
    async registerTokenId(jti, expiresAtMs) {
      sweep();
      if (tokenIds.has(jti)) return false;
      tokenIds.set(jti, expiresAtMs);
      return true;
    },
  };
}

function sealKey(secret) {
  if (typeof secret !== 'string' || secret.length < 32) {
    throw new TekSifreError('config', 'Mühürleme sırrı en az 32 karakter olmalıdır.');
  }
  return createHash('sha256').update(secret, 'utf8').digest();
}

/**
 * Bir değeri şifreleyip imzalar (A256GCM). Giriş başlarken üretilen `pending` nesnesini sunucuda oturum deposu
 * olmadan, kısa ömürlü bir HttpOnly çerezde taşımak için kullanılır.
 */
export async function sealValue(data, secret, maxAgeSeconds = 600) {
  const now = Math.floor(Date.now() / 1000);
  return new EncryptJWT({ d: data })
    .setProtectedHeader({ alg: 'dir', enc: 'A256GCM' })
    .setIssuedAt(now)
    .setExpirationTime(now + maxAgeSeconds)
    .encrypt(sealKey(secret));
}

/** {@link sealValue} ile mühürlenmiş değeri açar; değiştirilmiş veya süresi dolmuşsa hata fırlatır. */
export async function unsealValue(value, secret) {
  try {
    const { payload } = await jwtDecrypt(String(value ?? ''), sealKey(secret), { clockTolerance: 5 });
    return payload.d;
  } catch (error) {
    if (error instanceof TekSifreError) throw error;
    throw new TekSifreError('sealed_invalid', 'Mühürlü değer açılamadı (değiştirilmiş veya süresi dolmuş).');
  }
}

/**
 * TekSifre istemcisi oluşturur.
 * @param {import('./index.js').TekSifreClientOptions} options
 */
export function createTekSifreClient(options) {
  const settings = {
    issuer: normalizeIssuer(options?.issuer ?? 'http://localhost:5000'),
    clientId: options?.clientId,
    clientSecret: options?.clientSecret || null,
    redirectUri: options?.redirectUri,
    postLogoutRedirectUri: options?.postLogoutRedirectUri ?? null,
    scope: options?.scope ?? DEFAULT_SCOPE,
    roleMap: options?.roleMap ?? {},
    sessionLifetimeSeconds: options?.sessionLifetimeSeconds ?? EIGHT_HOURS_SECONDS,
  };
  const store = options?.revocationStore ?? createMemoryRevocationStore({ retentionMs: (settings.sessionLifetimeSeconds + 3600) * 1000 });

  if (!settings.clientId) throw new TekSifreError('config', 'clientId zorunludur.');
  if (!settings.scope.split(' ').includes('openid')) settings.scope = `openid ${settings.scope}`;

  let configurationPromise;
  let keySet;
  let keySetUri;

  async function discover() {
    const server = new URL(settings.issuer);
    const execute = server.protocol === 'http:' ? [oidc.allowInsecureRequests] : [];
    const auth = settings.clientSecret ? oidc.ClientSecretBasic(settings.clientSecret) : oidc.None();
    const configuration = await oidc.discovery(
      server,
      settings.clientId,
      { redirect_uris: settings.redirectUri ? [settings.redirectUri] : undefined, response_types: ['code'] },
      auth,
      { execute, timeout: 10 },
    );
    if (!configuration.serverMetadata().code_challenge_methods_supported?.includes('S256')) {
      throw new TekSifreError('config', 'TekSifre PKCE S256 desteğini bildirmiyor.');
    }
    return configuration;
  }

  /** Keşif belgesi ilk gerektiğinde okunur; başarısız olursa bir sonraki çağrıda yeniden denenir. */
  function getConfiguration() {
    if (!configurationPromise) {
      configurationPromise = discover().catch((error) => {
        configurationPromise = undefined;
        throw error;
      });
    }
    return configurationPromise;
  }

  /** TekSifre imza anahtarları. Bilinmeyen "kid" gelirse jose JWKS'i yeniden indirir (anahtar döndürme). */
  async function getKeySet() {
    const { jwks_uri: uri } = (await getConfiguration()).serverMetadata();
    if (!uri) throw new TekSifreError('config', 'Keşif belgesinde jwks_uri yok.');
    if (!keySet || keySetUri !== uri) {
      keySetUri = uri;
      keySet = createRemoteJWKSet(new URL(uri), { timeoutDuration: 5000, cooldownDuration: 2000, cacheMaxAge: 10 * 60 * 1000 });
    }
    return keySet;
  }

  function requireRedirectUri() {
    if (!settings.redirectUri) throw new TekSifreError('config', 'redirectUri zorunludur (giriş akışı için).');
  }

  /**
   * Girişi başlatır. Dönen `pending` sunucuda saklanır (oturum deposu ya da sealValue ile şifreli kısa ömürlü çerez)
   * ve dönüşte completeLogin'e verilir. Kullanıcı `url` adresine yönlendirilir.
   */
  async function beginLogin({ returnTo } = {}) {
    requireRedirectUri();
    const configuration = await getConfiguration();
    const codeVerifier = oidc.randomPKCECodeVerifier();
    const state = oidc.randomState();
    const nonce = oidc.randomNonce();
    const url = oidc.buildAuthorizationUrl(configuration, {
      redirect_uri: settings.redirectUri,
      scope: settings.scope,
      code_challenge: await oidc.calculatePKCECodeChallenge(codeVerifier),
      code_challenge_method: 'S256',
      state,
      nonce,
    });
    return { url: url.href, pending: { state, nonce, codeVerifier, returnTo: safeReturnTo(returnTo), startedAt: Date.now() } };
  }

  async function verifyIdTokenClaims(idToken) {
    try {
      const { payload, protectedHeader } = await jwtVerify(idToken, await getKeySet(), {
        issuer: settings.issuer,
        audience: settings.clientId,
        algorithms: ['RS256'],
        clockTolerance: CLOCK_TOLERANCE_SECONDS,
        requiredClaims: ['sub', 'exp', 'iat'],
      });
      // Aynı anahtarla imzalanan başka belirteç türleri (logout_token, rol sorgusu) ID token yerine geçemez.
      const type = typeof protectedHeader.typ === 'string' ? protectedHeader.typ.toLowerCase() : null;
      if ((type !== null && type !== 'jwt') || 'events' in payload) {
        throw new TekSifreError('id_token_invalid', 'ID token türünde değil.');
      }
      return payload;
    } catch (error) {
      throw new TekSifreError('id_token_invalid', `ID token doğrulanamadı (${error.code ?? error.name}).`);
    }
  }

  /**
   * TekSifre'nin dönüşünü işler: state / PKCE / nonce, kodun token'a çevrilmesi, ID token imzası, userinfo.
   * @returns {Promise<import('./index.js').TekSifreLogin>}
   */
  async function completeLogin(currentUrl, pending) {
    requireRedirectUri();
    if (!pending?.state || !pending?.codeVerifier || Date.now() - (pending.startedAt ?? 0) > LOGIN_TIMEOUT_MS) {
      throw new TekSifreError('login_expired', 'Giriş isteği bulunamadı veya süresi doldu; giriş yeniden başlatılmalı.');
    }

    const configuration = await getConfiguration();
    let tokens;
    try {
      tokens = await oidc.authorizationCodeGrant(configuration, new URL(String(currentUrl)), {
        pkceCodeVerifier: pending.codeVerifier,
        expectedState: pending.state,
        expectedNonce: pending.nonce,
        idTokenExpected: true,
      });
    } catch (error) {
      const code = error instanceof oidc.AuthorizationResponseError || error instanceof oidc.ResponseBodyError ? error.error : 'login_failed';
      throw new TekSifreError(code, `TekSifre girişi tamamlanamadı (${code}).`);
    }

    const claims = await verifyIdTokenClaims(tokens.id_token);
    // fetchUserInfo, userinfo'daki "sub" değerinin ID token'dakiyle aynı olduğunu da denetler.
    const userInfo = await oidc.fetchUserInfo(configuration, tokens.access_token, claims.sub);
    const user = userFromClaims({ ...claims, ...userInfo, sid: claims.sid }, settings.roleMap);

    // Çıkış bildirimi, giriş tamamlanmadan hemen önce gelmiş olabilir.
    if (user.sid && (await store.isRevoked({ sid: user.sid }))) {
      throw new TekSifreError('session_revoked', 'TekSifre oturumu bu sırada kapatıldı; giriş yeniden başlatılmalı.');
    }

    const loginAt = Date.now();
    return {
      user,
      idToken: tokens.id_token,
      loginAt,
      expiresAt: loginAt + settings.sessionLifetimeSeconds * 1000,
      returnTo: safeReturnTo(pending.returnTo),
    };
  }

  /**
   * Başka bir sunucudan (ör. web katmanı) gelen ID token'ı doğrular: imza, iss, aud (bu istemci), exp.
   * Web ve API ayrı çalışıyorsa API, web'in gönderdiği ID token'ı bununla doğrulayıp kendi oturumunu açar.
   */
  async function verifyIdToken(idToken) {
    if (typeof idToken !== 'string' || idToken.length === 0 || idToken.length > 16384) {
      throw new TekSifreError('id_token_invalid', 'ID token yok veya çok uzun.');
    }
    return userFromClaims(await verifyIdTokenClaims(idToken), settings.roleMap);
  }

  /** TekSifre çıkış adresi (RP-initiated logout). Yerel oturumu kapattıktan sonra kullanıcıyı buraya yönlendirin. */
  async function buildLogoutUrl({ idToken, state } = {}) {
    if (!settings.postLogoutRedirectUri) throw new TekSifreError('config', 'postLogoutRedirectUri tanımlı değil.');
    const parameters = { post_logout_redirect_uri: settings.postLogoutRedirectUri };
    if (idToken) parameters.id_token_hint = idToken;
    if (state) parameters.state = state;
    return oidc.buildEndSessionUrl(await getConfiguration(), parameters).href;
  }

  /** logout_token'ı doğrular (imza, iss, aud, iat/exp, jti, events, nonce yokluğu, sid/sub). Depoya yazmaz. */
  async function verifyLogoutToken(logoutToken) {
    if (typeof logoutToken !== 'string' || logoutToken.length === 0 || logoutToken.length > 8192) {
      throw new LogoutTokenError('logout_token parametresi yok veya çok uzun');
    }

    let result;
    try {
      result = await jwtVerify(logoutToken, await getKeySet(), {
        issuer: settings.issuer,
        audience: settings.clientId,
        algorithms: ['RS256'],
        clockTolerance: CLOCK_TOLERANCE_SECONDS,
        maxTokenAge: '10 minutes',
        requiredClaims: ['iat', 'exp', 'jti', 'events'],
      });
    } catch (error) {
      throw new LogoutTokenError(`imza veya temel claim doğrulaması başarısız (${error.code ?? error.name})`);
    }

    const { payload, protectedHeader } = result;
    const type = typeof protectedHeader.typ === 'string' ? protectedHeader.typ.toLowerCase() : null;
    if (type !== null && type !== 'logout+jwt' && type !== 'application/logout+jwt') {
      throw new LogoutTokenError('typ başlığı logout+jwt değil');
    }

    const events = payload.events;
    const event = events !== null && typeof events === 'object' && !Array.isArray(events) ? events[BACKCHANNEL_LOGOUT_EVENT] : undefined;
    if (event === null || typeof event !== 'object' || Array.isArray(event)) {
      throw new LogoutTokenError('events içinde back-channel logout üyesi yok');
    }
    if ('nonce' in payload) throw new LogoutTokenError('logout_token nonce içeremez');

    const sid = text(payload.sid);
    const sub = text(payload.sub);
    if (!sid && !sub) throw new LogoutTokenError('sub veya sid bulunmalı');

    return { sid, sub, jti: String(payload.jti), expiresAt: Number(payload.exp) * 1000 };
  }

  /** logout_token'ı doğrular, yeniden oynatmayı engeller ve oturumu (sid ya da kullanıcının tümü) iptal listesine yazar. */
  async function handleBackChannelLogout(logoutToken) {
    const { sid, sub, jti, expiresAt } = await verifyLogoutToken(logoutToken);
    if (!(await store.registerTokenId(jti, expiresAt))) {
      throw new LogoutTokenError('jti daha önce kullanılmış');
    }
    if (sid) {
      await store.revokeSession(sid);
    } else {
      await store.revokeSubject(sub, Date.now());
    }
    return { sid, sub };
  }

  /**
   * Web standardı Request → Response (Next.js route handler, Hono, Deno ...):
   * `export const POST = (request) => teksifre.backChannelLogoutResponse(request);`
   */
  async function backChannelLogoutResponse(request) {
    const headers = { 'cache-control': 'no-store', 'content-type': 'application/json; charset=utf-8' };
    const contentType = request.headers.get('content-type') ?? '';
    if (request.method !== 'POST' || !contentType.toLowerCase().startsWith('application/x-www-form-urlencoded')) {
      return new Response(JSON.stringify({ error: 'invalid_request', error_description: 'form POST bekleniyor' }), { status: 400, headers });
    }
    try {
      const form = new URLSearchParams(await request.text());
      await handleBackChannelLogout(form.get('logout_token'));
      return new Response(null, { status: 200, headers: { 'cache-control': 'no-store' } });
    } catch (error) {
      if (error instanceof LogoutTokenError) {
        return new Response(JSON.stringify({ error: 'invalid_request', error_description: error.message }), { status: 400, headers });
      }
      throw error;
    }
  }

  /**
   * TekSifre'nin rol sorgusu belirtecini doğrular: imza, iss, exp, typ = role-query+jwt (zorunlu),
   * aud = urn:teksifre:rol-sorgusu:<clientId> ve sub. ID token ve logout_token burada reddedilir.
   */
  async function verifyRoleQueryToken(token) {
    if (typeof token !== 'string' || token.length === 0 || token.length > 8192) {
      throw new RoleQueryTokenError('role_query_token parametresi yok veya çok uzun');
    }

    let result;
    try {
      result = await jwtVerify(token, await getKeySet(), {
        issuer: settings.issuer,
        audience: ROLE_QUERY_AUDIENCE_PREFIX + settings.clientId,
        algorithms: ['RS256'],
        clockTolerance: CLOCK_TOLERANCE_SECONDS,
        maxTokenAge: '10 minutes',
        requiredClaims: ['iat', 'exp', 'sub'],
      });
    } catch (error) {
      throw new RoleQueryTokenError(`imza veya temel claim doğrulaması başarısız (${error.code ?? error.name})`);
    }

    const type = typeof result.protectedHeader.typ === 'string' ? result.protectedHeader.typ.toLowerCase() : null;
    if (type !== ROLE_QUERY_TOKEN_TYPE) throw new RoleQueryTokenError('typ başlığı role-query+jwt değil');

    const sub = text(result.payload.sub);
    if (!sub) throw new RoleQueryTokenError('sub yok');
    return { sub };
  }

  /**
   * TekSifre ana ekranının rol sorgusunu yanıtlar. Web standardı Request → Response:
   * `export const POST = (request) => teksifre.roleQueryResponse(request, async (sub) => ...);`
   *
   * `resolve(sub)` şunlardan birini döndürür:
   * - rol adları dizisi (ekranda görünecek adlar; boş olabilir) → kullanıcının kaydı var, kart rollerle gösterilir
   * - `null` → kullanıcının bu uygulamada kaydı yok, kart gösterilmez
   * - `undefined` → bilinmiyor, kart rol bilgisi olmadan gösterilir
   * Yalnızca gösterim içindir; yetki denetimi uygulamada kalır.
   */
  async function roleQueryResponse(request, resolve) {
    const headers = { 'cache-control': 'no-store', 'content-type': 'application/json; charset=utf-8' };
    const invalid = (description) =>
      new Response(JSON.stringify({ error: 'invalid_request', error_description: description }), { status: 400, headers });
    const contentType = request.headers.get('content-type') ?? '';
    if (request.method !== 'POST' || !contentType.toLowerCase().startsWith('application/x-www-form-urlencoded')) {
      return invalid('form POST bekleniyor');
    }

    let sub;
    try {
      ({ sub } = await verifyRoleQueryToken(new URLSearchParams(await request.text()).get('role_query_token')));
    } catch (error) {
      if (error instanceof RoleQueryTokenError) return invalid(error.message);
      throw error;
    }

    const answer = await resolve(sub);
    if (answer === undefined) return new Response(null, { status: 204, headers: { 'cache-control': 'no-store' } });
    if (answer === null) return new Response(JSON.stringify({ erisim: false, roller: [] }), { status: 200, headers });
    if (!Array.isArray(answer)) throw new TypeError('roleQueryResponse: resolve bir dizi, null ya da undefined döndürmelidir.');
    const roller = [...new Set(answer.filter((r) => typeof r === 'string').map((r) => r.trim()).filter(Boolean))];
    return new Response(JSON.stringify({ erisim: true, roller }), { status: 200, headers });
  }

  /**
   * Yerel oturum hâlâ geçerli mi? Her istekte (ya da oturum okunurken) çağrılır: TekSifre back-channel logout ile
   * kapattıysa veya mutlak ömür (varsayılan 8 saat) dolduysa false.
   */
  async function isSessionActive({ sid, sub, loginAt }) {
    if (loginAt == null || Date.now() - loginAt > settings.sessionLifetimeSeconds * 1000) return false;
    return !(await store.isRevoked({ sid, sub, loginAt }));
  }

  return Object.freeze({
    settings: Object.freeze({ ...settings, clientSecret: settings.clientSecret ? '***' : null }),
    getConfiguration,
    beginLogin,
    completeLogin,
    verifyIdToken,
    buildLogoutUrl,
    verifyLogoutToken,
    handleBackChannelLogout,
    backChannelLogoutResponse,
    verifyRoleQueryToken,
    roleQueryResponse,
    isSessionActive,
    mapRoles: (roles) => mapRoles(roles, settings.roleMap),
    userFromClaims: (claims) => userFromClaims(claims, settings.roleMap),
  });
}

/**
 * next-auth v4 için TekSifre sağlayıcısı (next-auth'a bağımlılık yoktur; düz bir yapılandırma nesnesi döner).
 * Kullanıcı bilgileri ID token'dan okunur ve `user.teksifre` alanına konur; jwt/session geri çağrılarında taşıyın.
 */
export function nextAuthProvider({ issuer = 'http://localhost:5000', clientId, clientSecret, scope = DEFAULT_SCOPE, roleMap = {} } = {}) {
  const normalized = normalizeIssuer(issuer);
  if (!clientId) throw new TekSifreError('config', 'clientId zorunludur.');
  return {
    id: 'teksifre',
    name: 'TekSifre',
    type: 'oauth',
    wellKnown: `${normalized}/.well-known/openid-configuration`,
    authorization: { params: { scope } },
    idToken: true,
    checks: ['pkce', 'state', 'nonce'],
    clientId,
    clientSecret,
    client: { token_endpoint_auth_method: clientSecret ? 'client_secret_basic' : 'none' },
    profile(profile) {
      const user = userFromClaims(profile, roleMap);
      return { id: profile.sub, name: user.displayName || user.name, email: user.email, image: null, teksifre: user };
    },
  };
}
