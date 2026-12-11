import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { exportJWK, generateKeyPair, SignJWT } from 'jose';
import {
  BACKCHANNEL_LOGOUT_EVENT,
  createTekSifreClient,
  LogoutTokenError,
  mapRoles,
  nextAuthProvider,
  safeReturnTo,
  sealValue,
  TekSifreError,
  unsealValue,
  userFromClaims,
} from '../src/index.js';

// Sahte TekSifre: keşif belgesi + JWKS sunan küçük bir HTTP sunucusu (localhost, rastgele port).
let server;
let issuer;
let keys;
let otherKeys;
const CLIENT_ID = 'test-uygulama';

before(async () => {
  keys = await generateKeyPair('RS256');
  otherKeys = await generateKeyPair('RS256');
  const jwk = { ...(await exportJWK(keys.publicKey)), kid: 'anahtar-1', alg: 'RS256', use: 'sig' };
  server = createServer((request, response) => {
    response.setHeader('content-type', 'application/json');
    if (request.url === '/.well-known/openid-configuration') {
      response.end(JSON.stringify({
        issuer,
        authorization_endpoint: `${issuer}/connect/authorize`,
        token_endpoint: `${issuer}/connect/token`,
        userinfo_endpoint: `${issuer}/connect/userinfo`,
        end_session_endpoint: `${issuer}/connect/endsession`,
        jwks_uri: `${issuer}/.well-known/jwks`,
        code_challenge_methods_supported: ['S256'],
        response_types_supported: ['code'],
        id_token_signing_alg_values_supported: ['RS256'],
      }));
    } else if (request.url === '/.well-known/jwks') {
      response.end(JSON.stringify({ keys: [jwk] }));
    } else {
      response.statusCode = 404;
      response.end('{}');
    }
  });
  await new Promise((resolve) => server.listen(0, 'localhost', resolve));
  issuer = `http://localhost:${server.address().port}`;
});

after(() => server.close());

function client(extra = {}) {
  return createTekSifreClient({
    issuer,
    clientId: CLIENT_ID,
    clientSecret: 'gizli',
    redirectUri: 'http://localhost:5090/api/auth/callback',
    postLogoutRedirectUri: 'http://localhost:5090/',
    roleMap: { Admin: ['IskurYoneticisi'], Student: ['Ogrenci'] },
    ...extra,
  });
}

async function logoutToken(change = {}, { typ = 'logout+jwt', key = keys.privateKey } = {}) {
  const claims = {
    sub: 'kullanici-1',
    sid: 'oturum-1',
    events: { [BACKCHANNEL_LOGOUT_EVENT]: {} },
    ...change,
  };
  for (const [name, value] of Object.entries(claims)) if (value === undefined) delete claims[name];
  let jwt = new SignJWT(claims).setProtectedHeader({ alg: 'RS256', kid: 'anahtar-1', typ }).setIssuer(change.iss ?? issuer)
    .setAudience(change.aud ?? CLIENT_ID).setIssuedAt().setExpirationTime('2m');
  if (!('jti' in change)) jwt = jwt.setJti(crypto.randomUUID());
  return jwt.sign(key);
}

function form(token) {
  return new Request('http://localhost/api/auth/backchannel-logout', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ logout_token: token }),
  });
}

test('rol eşleme: herhangi bir TekSifre rolü yeterli, çok rollü kullanıcı birden fazla uygulama rolü alır', () => {
  const map = { Instructor: ['AkademikPersonel'], Admin: ['SdsYoneticisi', 'BolumBaskani'] };
  assert.deepEqual(mapRoles(['AkademikPersonel', 'BolumBaskani'], map), ['Admin', 'Instructor']);
  assert.deepEqual(mapRoles(['Ogrenci'], map), []);
  assert.deepEqual(mapRoles(undefined, map), []);
});

test('kullanıcı claimlerden okunur; role dizisi veya tek değer olabilir; unvan rol değildir', () => {
  const user = userFromClaims({ sub: 'u1', name: 'Hakan Arslan', title: 'Prof. Dr.', role: ['AkademikPersonel', 'BolumBaskani'], department: 'Bilgisayar Mühendisliği' });
  assert.equal(user.displayName, 'Prof. Dr. Hakan Arslan');
  assert.deepEqual(user.roles, ['AkademikPersonel', 'BolumBaskani']);
  assert.equal(user.department, 'Bilgisayar Mühendisliği');
  assert.deepEqual(userFromClaims({ sub: 'u2', role: 'Ogrenci' }).roles, ['Ogrenci']);
});

test('dönüş adresi yalnızca bu sitede olabilir', () => {
  assert.equal(safeReturnTo('/basvurular?id=3'), '/basvurular?id=3');
  for (const bad of ['//kotu.site', '/\\kotu.site', 'https://kotu.site', '', null, '/a\nb']) {
    assert.equal(safeReturnTo(bad), '/');
  }
});

test('mühürlü değer açılır; değiştirilirse veya sır farklıysa reddedilir', async () => {
  const secret = 'x'.repeat(32);
  const sealed = await sealValue({ state: 's', n: 1 }, secret);
  assert.deepEqual(await unsealValue(sealed, secret), { state: 's', n: 1 });
  await assert.rejects(unsealValue(sealed.slice(0, -2) + 'AA', secret), { code: 'sealed_invalid' });
  await assert.rejects(unsealValue(sealed, 'y'.repeat(32)), { code: 'sealed_invalid' });
  await assert.rejects(sealValue({}, 'kisa'), { code: 'config' });
});

test('yalnızca localhost için http kabul edilir; clientId zorunlu', () => {
  assert.throws(() => createTekSifreClient({ issuer: 'http://sso.ornek.edu.tr', clientId: 'a' }), TekSifreError);
  assert.throws(() => createTekSifreClient({ issuer, clientId: '' }), TekSifreError);
  assert.doesNotThrow(() => createTekSifreClient({ issuer: 'https://sso.ornek.edu.tr', clientId: 'a' }));
});

test('giriş adresi PKCE (S256), state, nonce ve kapsamlarla üretilir', async () => {
  const { url, pending } = await client().beginLogin({ returnTo: '//kotu.site' });
  const parsed = new URL(url);
  assert.equal(parsed.origin + parsed.pathname, `${issuer}/connect/authorize`);
  assert.equal(parsed.searchParams.get('client_id'), CLIENT_ID);
  assert.equal(parsed.searchParams.get('response_type'), 'code');
  assert.equal(parsed.searchParams.get('code_challenge_method'), 'S256');
  assert.equal(parsed.searchParams.get('scope'), 'openid profile email roles kurum');
  assert.equal(parsed.searchParams.get('state'), pending.state);
  assert.equal(parsed.searchParams.get('nonce'), pending.nonce);
  assert.equal(pending.returnTo, '/');
});

test('süresi dolmuş giriş isteği reddedilir', async () => {
  const { pending } = await client().beginLogin();
  await assert.rejects(client().completeLogin('http://localhost:5090/api/auth/callback?code=x', { ...pending, startedAt: Date.now() - 11 * 60 * 1000 }), { code: 'login_expired' });
  await assert.rejects(client().completeLogin('http://localhost:5090/api/auth/callback?code=x', null), { code: 'login_expired' });
});

test('çıkış adresi id_token_hint ve kayıtlı dönüş adresiyle üretilir', async () => {
  const url = new URL(await client().buildLogoutUrl({ idToken: 'abc', state: 'st' }));
  assert.equal(url.origin + url.pathname, `${issuer}/connect/endsession`);
  assert.equal(url.searchParams.get('id_token_hint'), 'abc');
  assert.equal(url.searchParams.get('post_logout_redirect_uri'), 'http://localhost:5090/');
});

test('ID token doğrulanır: imza, iss, aud', async () => {
  const sign = (aud, key = keys.privateKey) => new SignJWT({ role: ['IskurYoneticisi', 'AkademikPersonel'], sid: 'oturum-9' })
    .setProtectedHeader({ alg: 'RS256', kid: 'anahtar-1' }).setIssuer(issuer).setAudience(aud).setSubject('u1')
    .setIssuedAt().setExpirationTime('5m').sign(key);

  const user = await client().verifyIdToken(await sign(CLIENT_ID));
  assert.equal(user.sub, 'u1');
  assert.equal(user.sid, 'oturum-9');
  assert.deepEqual(user.appRoles, ['Admin']);
  await assert.rejects(client().verifyIdToken(await sign('baska-uygulama')), { code: 'id_token_invalid' });
  await assert.rejects(client().verifyIdToken(await sign(CLIENT_ID, otherKeys.privateKey)), { code: 'id_token_invalid' });
});

test('back-channel logout: geçerli token oturumu kapatır, aynı token ikinci kez kabul edilmez', async () => {
  const teksifre = client();
  const loginAt = Date.now();
  assert.equal(await teksifre.isSessionActive({ sid: 'oturum-1', sub: 'kullanici-1', loginAt }), true);
  assert.equal(await teksifre.isSessionActive({ sid: 'oturum-2', sub: 'kullanici-1', loginAt }), true);

  const token = await logoutToken();
  assert.equal((await teksifre.backChannelLogoutResponse(form(token))).status, 200);
  assert.equal(await teksifre.isSessionActive({ sid: 'oturum-1', sub: 'kullanici-1', loginAt }), false);
  assert.equal(await teksifre.isSessionActive({ sid: 'oturum-2', sub: 'kullanici-1', loginAt }), true);

  const replay = await teksifre.backChannelLogoutResponse(form(token));
  assert.equal(replay.status, 400);
  assert.match((await replay.json()).error_description, /jti/);
});

test('sid içermeyen bildirim kullanıcının önceki tüm oturumlarını kapatır, sonraki girişi değil', async () => {
  const teksifre = client();
  const before = Date.now() - 1000;
  await teksifre.handleBackChannelLogout(await logoutToken({ sid: undefined }));
  assert.equal(await teksifre.isSessionActive({ sid: 'herhangi', sub: 'kullanici-1', loginAt: before }), false);
  assert.equal(await teksifre.isSessionActive({ sid: 'yeni', sub: 'kullanici-1', loginAt: Date.now() + 1000 }), true);
});

test('geçersiz logout token reddedilir', async () => {
  const teksifre = client();
  const cases = [
    await logoutToken({ aud: 'baska-uygulama' }),
    await logoutToken({ iss: 'http://sahte' }),
    await logoutToken({ nonce: 'n' }),
    await logoutToken({ events: {} }),
    await logoutToken({ sid: undefined, sub: undefined }),
    await logoutToken({ jti: undefined }),
    await logoutToken({}, { typ: 'JWT+id' }),
    await logoutToken({}, { key: otherKeys.privateKey }),
    'bicimsiz',
  ];
  for (const token of cases) {
    await assert.rejects(teksifre.handleBackChannelLogout(token), LogoutTokenError);
  }
  const wrongType = await teksifre.backChannelLogoutResponse(new Request('http://localhost/x', { method: 'POST', body: '{}', headers: { 'content-type': 'application/json' } }));
  assert.equal(wrongType.status, 400);
});

test('oturum 8 saat sonra geçersiz', async () => {
  const teksifre = client();
  assert.equal(await teksifre.isSessionActive({ sid: 's', sub: 'u', loginAt: Date.now() - 8 * 3600 * 1000 - 1000 }), false);
  assert.equal(await teksifre.isSessionActive({ sid: 's', sub: 'u', loginAt: null }), false);
});

test('next-auth sağlayıcısı ID token claimlerinden kullanıcı üretir', () => {
  const provider = nextAuthProvider({ issuer, clientId: CLIENT_ID, clientSecret: 'gizli', roleMap: { Koordinator: ['CapYdpKoordinatoru'] } });
  assert.equal(provider.wellKnown, `${issuer}/.well-known/openid-configuration`);
  assert.deepEqual(provider.checks, ['pkce', 'state', 'nonce']);
  const profile = provider.profile({ sub: 'u1', name: 'Ayşe', role: ['AkademikPersonel', 'CapYdpKoordinatoru'], sid: 's1' });
  assert.equal(profile.id, 'u1');
  assert.deepEqual(profile.teksifre.appRoles, ['Koordinator']);
  assert.equal(profile.teksifre.sid, 's1');
});

async function roleQueryToken(change = {}, { typ = 'role-query+jwt', key = keys.privateKey } = {}) {
  const claims = { sub: 'kullanici-1', ...change };
  for (const [name, value] of Object.entries(claims)) if (value === undefined) delete claims[name];
  return new SignJWT(claims).setProtectedHeader({ alg: 'RS256', kid: 'anahtar-1', typ }).setIssuer(change.iss ?? issuer)
    .setAudience(change.aud ?? `urn:teksifre:rol-sorgusu:${CLIENT_ID}`).setIssuedAt().setExpirationTime('1m').setJti(crypto.randomUUID()).sign(key);
}

function roleForm(token) {
  return new Request('http://localhost/api/auth/roles', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ role_query_token: token }),
  });
}

test('rol sorgusu: roller, kayıt yok ve bilinmiyor yanıtları', async () => {
  const teksifre = client();
  const resolve = async (sub) => (sub === 'yonetici-1' ? ['Yönetici', ' Danışman ', 'Yönetici', ''] : sub === 'kayitsiz-1' ? null : undefined);

  const granted = await teksifre.roleQueryResponse(roleForm(await roleQueryToken({ sub: 'yonetici-1' })), resolve);
  assert.equal(granted.status, 200);
  assert.equal(granted.headers.get('cache-control'), 'no-store');
  assert.deepEqual(await granted.json(), { erisim: true, roller: ['Yönetici', 'Danışman'] });

  const denied = await teksifre.roleQueryResponse(roleForm(await roleQueryToken({ sub: 'kayitsiz-1' })), resolve);
  assert.deepEqual(await denied.json(), { erisim: false, roller: [] });

  const unknown = await teksifre.roleQueryResponse(roleForm(await roleQueryToken({ sub: 'baska-1' })), resolve);
  assert.equal(unknown.status, 204);
});

test('rol sorgusu yalnızca bu uygulama için imzalanmış rol sorgusu belirtecini kabul eder', async () => {
  const teksifre = client();
  let asked = 0;
  const resolve = async () => { asked += 1; return []; };
  const cases = [
    await roleQueryToken({}, { typ: 'JWT' }),
    await roleQueryToken({ aud: CLIENT_ID }),
    await roleQueryToken({ aud: 'urn:teksifre:rol-sorgusu:baska-uygulama' }),
    await roleQueryToken({ iss: 'http://sahte' }),
    await roleQueryToken({ sub: undefined }),
    await roleQueryToken({}, { key: otherKeys.privateKey }),
    await logoutToken(),
    'bicimsiz',
  ];
  for (const token of cases) {
    assert.equal((await teksifre.roleQueryResponse(roleForm(token), resolve)).status, 400);
  }
  assert.equal(asked, 0);

  // Tersi: rol sorgusu belirteci çıkış bildirimi ya da ID token olarak kullanılamaz; logout_token da ID token olamaz.
  await assert.rejects(teksifre.handleBackChannelLogout(await roleQueryToken()), LogoutTokenError);
  await assert.rejects(teksifre.verifyIdToken(await roleQueryToken()), { code: 'id_token_invalid' });
  await assert.rejects(teksifre.verifyIdToken(await roleQueryToken({ aud: CLIENT_ID })), { code: 'id_token_invalid' });
  await assert.rejects(teksifre.verifyIdToken(await logoutToken()), { code: 'id_token_invalid' });
});
