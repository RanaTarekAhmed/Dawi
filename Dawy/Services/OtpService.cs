using System.Security.Cryptography;
using System.Text;
using Dawi.Data;
using Dawi.Models;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Services
{
    public sealed class OtpIssueResult
    {
        public bool Success { get; init; }
        public string? Code { get; init; }
        public string? Error { get; init; }
        public int RetryAfterSeconds { get; init; }

        public static OtpIssueResult Ok(string code) => new() { Success = true, Code = code };

        public static OtpIssueResult Fail(string error, int retryAfterSeconds = 0) =>
            new() { Success = false, Error = error, RetryAfterSeconds = retryAfterSeconds };
    }

    /// <summary>
    /// إنشاء أكواد OTP والتحقق منها. الكود يُخزَّن كـ HMAC-SHA256 ولا يُحفظ نصًا صريحًا.
    /// </summary>
    public class OtpService
    {
        public const int ValidMinutes = 10;
        public const int MaxAttempts = 5;
        private const int ResendCooldownSeconds = 60;
        private const int MaxCodesPerHour = 5;

        private readonly DawiContext _context;
        private static readonly byte[] FallbackSecret = RandomNumberGenerator.GetBytes(32);
        private readonly byte[] _secret;

        public OtpService(DawiContext context, IConfiguration configuration, ILogger<OtpService> logger)
        {
            _context = context;

            var configuredSecret = configuration["Otp:Secret"];
            if (string.IsNullOrWhiteSpace(configuredSecret))
            {
                _secret = FallbackSecret;
                logger.LogWarning(
                    "Otp:Secret غير مهيأ. تم توليد مفتاح مؤقت لهذه الجلسة؛ الأكواد الحالية ستصبح غير صالحة بعد إعادة التشغيل.");
            }
            else
            {
                _secret = SHA256.HashData(Encoding.UTF8.GetBytes(configuredSecret));
            }
        }

        public async Task<OtpIssueResult> CreateAsync(User user, string purpose, string destination)
        {
            var now = DateTime.UtcNow;

            var lastCode = await _context.OtpCodes
                .Where(o => o.UserId == user.UserId && o.Purpose == purpose)
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync();

            if (lastCode != null)
            {
                var elapsed = (int)(now - lastCode.CreatedAt).TotalSeconds;
                if (elapsed < ResendCooldownSeconds)
                {
                    var wait = Math.Max(1, ResendCooldownSeconds - elapsed);
                    return OtpIssueResult.Fail($"انتظر {wait} ثانية قبل طلب كود جديد.", wait);
                }
            }

            var codesLastHour = await _context.OtpCodes
                .CountAsync(o => o.UserId == user.UserId && o.Purpose == purpose && o.CreatedAt > now.AddHours(-1));

            if (codesLastHour >= MaxCodesPerHour)
                return OtpIssueResult.Fail("طلبت أكوادًا كثيرة. حاول مرة أخرى بعد ساعة.", 3600);

            var activeCodes = await _context.OtpCodes
                .Where(o => o.UserId == user.UserId && o.Purpose == purpose && o.ConsumedAt == null)
                .ToListAsync();

            foreach (var active in activeCodes)
                active.ConsumedAt = now;

            var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            _context.OtpCodes.Add(new OtpCode
            {
                UserId = user.UserId,
                Purpose = purpose,
                Destination = destination,
                CodeHash = Hash(code),
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(ValidMinutes)
            });

            await _context.SaveChangesAsync();
            return OtpIssueResult.Ok(code);
        }

        public async Task<bool> VerifyAsync(User user, string purpose, string code)
        {
            var normalized = (code ?? string.Empty).Trim();
            if (normalized.Length != 6 || !normalized.All(char.IsDigit))
                return false;

            var otp = await _context.OtpCodes
                .Where(o => o.UserId == user.UserId && o.Purpose == purpose && o.ConsumedAt == null)
                .OrderByDescending(o => o.OtpCodeId)
                .FirstOrDefaultAsync();

            if (otp == null)
                return false;

            var now = DateTime.UtcNow;

            if (otp.ExpiresAt <= now || otp.Attempts >= MaxAttempts)
            {
                otp.ConsumedAt = now;
                await _context.SaveChangesAsync();
                return false;
            }

            otp.Attempts++;

            bool matches;
            try
            {
                matches = CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(Hash(normalized)),
                    Convert.FromHexString(otp.CodeHash));
            }
            catch (FormatException)
            {
                matches = false;
            }

            if (!matches)
            {
                await _context.SaveChangesAsync();
                return false;
            }

            var activeCodes = await _context.OtpCodes
                .Where(o => o.UserId == user.UserId && o.Purpose == purpose && o.ConsumedAt == null)
                .ToListAsync();

            foreach (var active in activeCodes)
                active.ConsumedAt = now;

            await _context.SaveChangesAsync();
            return true;
        }

        private string Hash(string code)
        {
            using var hmac = new HMACSHA256(_secret);
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(code)));
        }
    }
}
