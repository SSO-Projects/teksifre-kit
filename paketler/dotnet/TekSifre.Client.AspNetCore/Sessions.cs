using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace TekSifre.Client.AspNetCore;

/// <summary>
/// TekSifre'nin back-channel logout ile kapattığı oturumların kaydı. Oturum çerezi her istekte bu depoya sorulur.
/// Varsayılan bellek içidir (tek sunucu). Birden çok sunucu / sunucusuz ortamda
/// <c>services.AddTekSifreDistributedSessionStore()</c> ile ortak önbelleğe (Redis vb.) alınır.
/// </summary>
public interface ITekSifreSessionStore
{
    /// <summary>Belirli bir TekSifre oturumunu (sid) kapatılmış olarak işaretler.</summary>
    Task RevokeSessionAsync(string sid, CancellationToken cancellationToken);

    /// <summary>sid'siz bildirim: kullanıcının (sub) bu ana kadar açılmış tüm oturumları kapatılır.</summary>
    Task RevokeSubjectAsync(string sub, DateTimeOffset revokedAt, CancellationToken cancellationToken);

    /// <param name="loginTime">Yerel oturumun açıldığı an; kullanıcı düzeyindeki iptal yalnızca ondan önceki oturumları kapsar.</param>
    Task<bool> IsRevokedAsync(string? sid, string? sub, DateTimeOffset? loginTime, CancellationToken cancellationToken);

    /// <summary>logout_token'ın jti değerini kaydeder; daha önce görüldüyse <c>false</c> (yeniden oynatma).</summary>
    Task<bool> TryRegisterTokenIdAsync(string jti, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}

/// <summary>Bellek içi depo. Uygulama yeniden başlarsa kayıtlar kaybolur; tek sunuculu kurulum için yeterlidir.</summary>
public sealed class MemoryTekSifreSessionStore : ITekSifreSessionStore
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _subjects = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _tokenIds = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;
    private readonly TimeSpan _retention;
    private long _lastSweepTicks;

    public MemoryTekSifreSessionStore(IOptions<TekSifreClientOptions> options, TimeProvider time)
    {
        _time = time;
        _retention = options.Value.SessionLifetime + TimeSpan.FromHours(1);
    }

    public Task RevokeSessionAsync(string sid, CancellationToken cancellationToken)
    {
        Sweep();
        _sessions[sid] = _time.GetUtcNow();
        return Task.CompletedTask;
    }

    public Task RevokeSubjectAsync(string sub, DateTimeOffset revokedAt, CancellationToken cancellationToken)
    {
        Sweep();
        _subjects[sub] = revokedAt;
        return Task.CompletedTask;
    }

    public Task<bool> IsRevokedAsync(string? sid, string? sub, DateTimeOffset? loginTime, CancellationToken cancellationToken)
    {
        var revoked = (!string.IsNullOrEmpty(sid) && _sessions.ContainsKey(sid))
                      || (!string.IsNullOrEmpty(sub) && _subjects.TryGetValue(sub, out var at) && (loginTime is null || loginTime.Value <= at));
        return Task.FromResult(revoked);
    }

    public Task<bool> TryRegisterTokenIdAsync(string jti, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        Sweep();
        return Task.FromResult(_tokenIds.TryAdd(jti, expiresAt));
    }

    private void Sweep()
    {
        var now = _time.GetUtcNow();
        var last = Interlocked.Read(ref _lastSweepTicks);
        if (now.UtcTicks - last < TimeSpan.FromMinutes(5).Ticks || Interlocked.CompareExchange(ref _lastSweepTicks, now.UtcTicks, last) != last)
        {
            return;
        }

        foreach (var (key, at) in _sessions)
        {
            if (now - at > _retention)
            {
                _sessions.TryRemove(key, out _);
            }
        }

        foreach (var (key, at) in _subjects)
        {
            if (now - at > _retention)
            {
                _subjects.TryRemove(key, out _);
            }
        }

        foreach (var (key, expiresAt) in _tokenIds)
        {
            if (now - expiresAt > TimeSpan.FromMinutes(10))
            {
                _tokenIds.TryRemove(key, out _);
            }
        }
    }
}

/// <summary>
/// <see cref="IDistributedCache"/> (Redis, SQL Server ...) üzerinde depo: birden çok sunucu aynı iptal listesini görür.
/// Not: jti kaydı "oku, yoksa yaz" biçimindedir (atomik değildir); aynı token'ın iki sunucuya aynı anda gelmesi
/// pratikte zararsızdır, çünkü iki işlem de aynı oturumu kapatır.
/// </summary>
public sealed class DistributedTekSifreSessionStore : ITekSifreSessionStore
{
    private const string Prefix = "teksifre:";
    private readonly IDistributedCache _cache;
    private readonly TimeProvider _time;
    private readonly TimeSpan _retention;

    public DistributedTekSifreSessionStore(IDistributedCache cache, IOptions<TekSifreClientOptions> options, TimeProvider time)
    {
        _cache = cache;
        _time = time;
        _retention = options.Value.SessionLifetime + TimeSpan.FromHours(1);
    }

    public Task RevokeSessionAsync(string sid, CancellationToken cancellationToken) =>
        SetAsync(Prefix + "sid:" + sid, _time.GetUtcNow(), _retention, cancellationToken);

    public Task RevokeSubjectAsync(string sub, DateTimeOffset revokedAt, CancellationToken cancellationToken) =>
        SetAsync(Prefix + "sub:" + sub, revokedAt, _retention, cancellationToken);

    public async Task<bool> IsRevokedAsync(string? sid, string? sub, DateTimeOffset? loginTime, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(sid) && await _cache.GetStringAsync(Prefix + "sid:" + sid, cancellationToken) is not null)
        {
            return true;
        }

        if (string.IsNullOrEmpty(sub))
        {
            return false;
        }

        var value = await _cache.GetStringAsync(Prefix + "sub:" + sub, cancellationToken);
        return value is not null
               && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
               && (loginTime is null || loginTime.Value.UtcTicks <= ticks);
    }

    public async Task<bool> TryRegisterTokenIdAsync(string jti, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        var key = Prefix + "jti:" + jti;
        if (await _cache.GetStringAsync(key, cancellationToken) is not null)
        {
            return false;
        }

        var keep = expiresAt - _time.GetUtcNow() + TimeSpan.FromMinutes(10);
        await SetAsync(key, expiresAt, keep > TimeSpan.Zero ? keep : TimeSpan.FromMinutes(10), cancellationToken);
        return true;
    }

    private Task SetAsync(string key, DateTimeOffset value, TimeSpan lifetime, CancellationToken cancellationToken) =>
        _cache.SetStringAsync(
            key,
            value.UtcTicks.ToString(CultureInfo.InvariantCulture),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime },
            cancellationToken);
}
