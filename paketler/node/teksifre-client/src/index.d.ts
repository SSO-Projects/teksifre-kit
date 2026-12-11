// @teksifre/client tür tanımları.
import type { Configuration } from 'openid-client';

export declare const TekSifreRoles: Readonly<{
  Ogrenci: 'Ogrenci';
  AkademikPersonel: 'AkademikPersonel';
  IdariPersonel: 'IdariPersonel';
  SistemYoneticisi: 'SistemYoneticisi';
}>;

export declare const DEFAULT_SCOPE: string;
export declare const BACKCHANNEL_LOGOUT_EVENT: string;

/** Uygulama rolü → bu rolü veren TekSifre rolleri (herhangi biri yeterli). */
export type RoleMap = Record<string, string[]>;

export interface TekSifreUser {
  /** Değişmeyen TekSifre kimliği. Yerel kullanıcıyı bununla eşleştirin. */
  sub: string | null;
  /** TekSifre oturum kimliği (back-channel logout bununla gelir). */
  sid: string | null;
  name: string | null;
  givenName: string | null;
  familyName: string | null;
  username: string | null;
  email: string | null;
  emailVerified: boolean;
  /** Unvan (ör. "Prof. Dr."). Rol değildir. */
  title: string | null;
  userType: string | null;
  studentNo: string | null;
  personnelNo: string | null;
  /** Bölümün ADI (ör. "Bilgisayar Mühendisliği"), kodu değil. */
  department: string | null;
  /** TekSifre rolleri (birden fazla olabilir). */
  roles: string[];
  /** roleMap ile türetilen uygulama rolleri. */
  appRoles: string[];
  /** Unvan + ad. */
  displayName: string;
}

export interface PendingLogin {
  state: string;
  nonce: string;
  codeVerifier: string;
  returnTo: string;
  startedAt: number;
}

export interface TekSifreLogin {
  user: TekSifreUser;
  /** Çıkışta id_token_hint olarak kullanılır; sunucuda saklayın, tarayıcıya göndermeyin. */
  idToken: string;
  /** Yerel oturumun başladığı an (ms). isSessionActive'e verilir. */
  loginAt: number;
  /** Mutlak bitiş (ms). */
  expiresAt: number;
  returnTo: string;
}

export interface RevocationStore {
  revokeSession(sid: string): Promise<void>;
  revokeSubject(sub: string, at?: number): Promise<void>;
  isRevoked(input: { sid?: string | null; sub?: string | null; loginAt?: number | null }): Promise<boolean>;
  /** Daha önce görüldüyse false (yeniden oynatma). */
  registerTokenId(jti: string, expiresAtMs: number): Promise<boolean>;
}

export interface TekSifreClientOptions {
  /** Varsayılan http://localhost:5000. http yalnızca localhost için. */
  issuer?: string;
  clientId: string;
  /** Gizli istemci sırrı. Verilmezse açık istemci (PKCE, sırsız). */
  clientSecret?: string | null;
  /** TekSifre'de kayıtlı dönüş adresi (ör. http://localhost:5090/api/auth/callback). */
  redirectUri?: string;
  /** TekSifre'de kayıtlı çıkış sonrası adres. */
  postLogoutRedirectUri?: string;
  /** Varsayılan "openid profile email roles kurum". */
  scope?: string;
  roleMap?: RoleMap;
  /** Varsayılan bellek içi depo (tek süreç). */
  revocationStore?: RevocationStore;
  /** Yerel oturumun mutlak ömrü; varsayılan 8 saat. */
  sessionLifetimeSeconds?: number;
}

export interface TekSifreClient {
  readonly settings: Readonly<Omit<Required<TekSifreClientOptions>, 'revocationStore'>>;
  getConfiguration(): Promise<Configuration>;
  beginLogin(input?: { returnTo?: string }): Promise<{ url: string; pending: PendingLogin }>;
  completeLogin(currentUrl: URL | string, pending: PendingLogin | null | undefined): Promise<TekSifreLogin>;
  verifyIdToken(idToken: string): Promise<TekSifreUser>;
  buildLogoutUrl(input?: { idToken?: string | null; state?: string }): Promise<string>;
  verifyLogoutToken(logoutToken: string): Promise<{ sid: string | null; sub: string | null; jti: string; expiresAt: number }>;
  handleBackChannelLogout(logoutToken: string | null | undefined): Promise<{ sid: string | null; sub: string | null }>;
  backChannelLogoutResponse(request: Request): Promise<Response>;
  /** TekSifre rol sorgusu belirtecini doğrular (typ, aud, imza, süre). */
  verifyRoleQueryToken(token: string | null | undefined): Promise<{ sub: string }>;
  /**
   * TekSifre ana ekranının rol sorgusunu yanıtlar. `resolve`: rol adları dizisi (kaydı var), `null` (kaydı yok,
   * kart gizlenir) ya da `undefined` (bilinmiyor) döndürür.
   */
  roleQueryResponse(request: Request, resolve: (sub: string) => Promise<string[] | null | undefined> | string[] | null | undefined): Promise<Response>;
  isSessionActive(input: { sid?: string | null; sub?: string | null; loginAt: number | null | undefined }): Promise<boolean>;
  mapRoles(roles: string[]): string[];
  userFromClaims(claims: Record<string, unknown>): TekSifreUser;
}

export declare class TekSifreError extends Error {
  constructor(code: string, message: string);
  code: string;
}

export declare const ROLE_QUERY_TOKEN_TYPE: 'role-query+jwt';
export declare const ROLE_QUERY_AUDIENCE_PREFIX: 'urn:teksifre:rol-sorgusu:';

export declare class RoleQueryTokenError extends TekSifreError {
  constructor(message: string);
}

export declare class LogoutTokenError extends TekSifreError {
  constructor(message: string);
}

export declare function createTekSifreClient(options: TekSifreClientOptions): TekSifreClient;
export declare function createMemoryRevocationStore(options?: { retentionMs?: number }): RevocationStore;
export declare function mapRoles(roles: string[] | null | undefined, roleMap?: RoleMap): string[];
export declare function userFromClaims(claims: Record<string, unknown>, roleMap?: RoleMap): TekSifreUser;
export declare function safeReturnTo(value: unknown, fallback?: string): string;
export declare function sealValue(data: unknown, secret: string, maxAgeSeconds?: number): Promise<string>;
export declare function unsealValue<T = unknown>(value: string | null | undefined, secret: string): Promise<T>;

/** next-auth v4 sağlayıcı yapılandırması. */
export declare function nextAuthProvider(options: {
  issuer?: string;
  clientId: string;
  clientSecret?: string;
  scope?: string;
  roleMap?: RoleMap;
}): {
  id: 'teksifre';
  name: string;
  type: 'oauth';
  wellKnown: string;
  authorization: { params: { scope: string } };
  idToken: true;
  checks: string[];
  clientId: string;
  clientSecret?: string;
  client: { token_endpoint_auth_method: string };
  profile(profile: Record<string, unknown>): { id: string; name: string | null; email: string | null; image: null; teksifre: TekSifreUser };
};
