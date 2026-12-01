using System.Net;

namespace Dawi.Services
{
    public static class OtpEmailTemplate
    {
        public static string Build(string fullName, string code, int validMinutes)
        {
            var safeName = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(fullName) ? "مستخدم داوي" : fullName);

            return $@"<!DOCTYPE html>
<html lang=""ar"" dir=""rtl"">
<head>
    <meta charset=""utf-8"" />
    <meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
</head>
<body style=""margin:0;padding:0;background:#f4f7f7;font-family:Tahoma,Arial,sans-serif;color:#173b3b;"">
    <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background:#f4f7f7;padding:24px 12px;"">
        <tr>
            <td align=""center"">
                <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""max-width:520px;background:#ffffff;border:1px solid #d9e5e5;border-radius:16px;overflow:hidden;"">
                    <tr>
                        <td style=""background:#0f766e;padding:20px 24px;text-align:center;color:#ffffff;"">
                            <div style=""font-size:22px;font-weight:bold;"">داوي</div>
                            <div style=""font-size:12px;opacity:.85;margin-top:4px;"">معاً .. لصحة أفضل</div>
                        </td>
                    </tr>
                    <tr>
                        <td style=""padding:28px 24px 8px;text-align:right;"">
                            <p style=""margin:0 0 12px;font-size:16px;"">أهلاً {safeName}،</p>
                            <p style=""margin:0 0 20px;font-size:14px;line-height:1.9;color:#4b6161;"">
                                استخدم الكود التالي لتأكيد بريدك الإلكتروني وتفعيل حسابك في داوي:
                            </p>
                        </td>
                    </tr>
                    <tr>
                        <td align=""center"" style=""padding:0 24px 24px;"">
                            <div style=""display:inline-block;background:#ecfdf5;border:1px solid #99f6e4;border-radius:12px;padding:14px 28px;"">
                                <span style=""font-size:34px;font-weight:bold;letter-spacing:10px;color:#0f766e;direction:ltr;display:inline-block;"">{code}</span>
                            </div>
                        </td>
                    </tr>
                    <tr>
                        <td style=""padding:0 24px 28px;text-align:right;"">
                            <p style=""margin:0 0 8px;font-size:13px;color:#4b6161;line-height:1.8;"">
                                الكود صالح لمدة <strong>{validMinutes} دقائق</strong> من وقت الإرسال.
                            </p>
                            <p style=""margin:0;font-size:12px;color:#7a8f8f;line-height:1.8;"">
                                لو لم تطلب هذا الكود، يمكنك تجاهل الرسالة. لا تشارك الكود مع أي شخص.
                            </p>
                        </td>
                    </tr>
                    <tr>
                        <td style=""background:#f8fbfb;border-top:1px solid #e5eeee;padding:14px 24px;text-align:center;font-size:11px;color:#8aa0a0;"">
                            هذه رسالة آلية من منصة داوي.
                        </td>
                    </tr>
                </table>
            </td>
        </tr>
    </table>
</body>
</html>";
        }
    }
}
