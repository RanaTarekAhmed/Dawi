using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Dawi.ViewModels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Dawi.Controllers
{
    public class AccountController : Controller
    {
        private readonly DawiContext _context;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly OtpService _otpService;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<AccountController> _logger;
        private readonly IConfiguration _configuration;

        public AccountController(
            DawiContext context,
            IPasswordHasher<User> passwordHasher,
            IWebHostEnvironment webHostEnvironment,
            OtpService otpService,
            IEmailSender emailSender,
            ILogger<AccountController> logger,
            IConfiguration configuration)
        {
            _context = context;
            _passwordHasher = passwordHasher;
            _webHostEnvironment = webHostEnvironment;
            _otpService = otpService;
            _emailSender = emailSender;
            _logger = logger;
            _configuration = configuration;
        }

        private bool GoogleEnabled =>
            !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientId"]) &&
            !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientSecret"]);

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            ViewBag.GoogleEnabled = GoogleEnabled;
            base.OnActionExecuting(context);
        }

        // GET: /Account/Register
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            var model = new RegisterViewModel { Role = Roles.Beneficiary };

            if (TempData["GoogleSignUpEmail"] is string googleEmail)
            {
                model.Email = googleEmail;
                model.FullName = TempData["GoogleSignUpName"] as string ?? string.Empty;
                model.GoogleId = TempData["GoogleSignUpId"] as string ?? string.Empty;
                ViewBag.GoogleSignup = true;
                KeepGoogleSignupTempData();
            }

            return View(model);
        }

        // POST: /Account/Register
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            var googleSignUpId = TempData["GoogleSignUpId"] as string;
            var googleSignUpEmail = TempData["GoogleSignUpEmail"] as string;

            // احتفظ بالقيم لطلب واحد إضافي حتى لا تُفقد لو ظهرت أخطاء تحقق.
            if (!string.IsNullOrWhiteSpace(googleSignUpId))
            {
                TempData["GoogleSignUpId"] = googleSignUpId;
                TempData["GoogleSignUpEmail"] = googleSignUpEmail;
                TempData["GoogleSignUpName"] = TempData["GoogleSignUpName"] as string;
            }

            if (!string.IsNullOrWhiteSpace(model.GoogleId))
            {
                if (string.IsNullOrWhiteSpace(googleSignUpId) ||
                    !string.Equals(model.GoogleId, googleSignUpId, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(googleSignUpEmail))
                {
                    model.GoogleId = string.Empty;
                    ModelState.AddModelError(string.Empty, "جلسة Google غير صالحة. أعد المحاولة من زر Google.");
                }
                else
                {
                    // الإيميل المؤكد من Google هو المعتمد ولا يمكن تعديله في النموذج.
                    model.Email = googleSignUpEmail;
                }
            }

            if (!ModelState.IsValid)
                return View(model);
            var requstedRole = model.Role?.Trim() ?? string.Empty;
            if (string.Equals(requstedRole,Roles.Admin, StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(model.Role), "لا يمكن إنشاء حساب مدير من صفحة التسجيل.");
                return View(model);
            }
            if (!Roles.IsSelfAssignable(requstedRole))
            {
                ModelState.AddModelError(nameof(model.Role), "نوع الحساب غير صالح.");
                return View(model);
            }


            if (requstedRole == Roles.Pharmacist)
            {
                if (string.IsNullOrWhiteSpace(model.PharmacyName))
                    ModelState.AddModelError(nameof(model.PharmacyName), "اسم الصيدلية مطلوب.");

                if (string.IsNullOrWhiteSpace(model.PharmacyAddress))
                    ModelState.AddModelError(nameof(model.PharmacyAddress), "عنوان الصيدلية مطلوب.");

                if (string.IsNullOrWhiteSpace(model.PharmacyCity))
                    ModelState.AddModelError(nameof(model.PharmacyCity), "مدينة الصيدلية مطلوبة.");

                if (string.IsNullOrWhiteSpace(model.PharmacyPhoneNumber))
                    ModelState.AddModelError(nameof(model.PharmacyPhoneNumber), "رقم هاتف الصيدلية مطلوب.");

                if (model.PharmacyLicenseFile == null || model.PharmacyLicenseFile.Length == 0)
                    ModelState.AddModelError(nameof(model.PharmacyLicenseFile), "يرجى رفع رخصة مزاولة المهنة.");

                if (model.PharmacyIdentityFile == null || model.PharmacyIdentityFile.Length == 0)
                    ModelState.AddModelError(nameof(model.PharmacyIdentityFile), "يرجى رفع صورة البطاقة أو السجل التجاري.");

                if (!ModelState.IsValid)
                    return View(model);
            }

            var email = model.Email.Trim();
            var nationalId = model.NationalId.Trim();

            if (await _context.Users.AnyAsync(u => u.Email == email))
            {
                ModelState.AddModelError(nameof(model.Email), "البريد الإلكتروني مستخدم بالفعل.");
                return View(model);
            }

            if (await _context.Users.AnyAsync(u => u.NationalId == nationalId))
            {
                ModelState.AddModelError(nameof(model.NationalId), "الرقم القومي مسجل بالفعل.");
                return View(model);
            }

            string? licenseUrl = null;
            string? identityUrl = null;
            if (requstedRole == Roles.Pharmacist)
            {
                var (licenseResult, licenseError) = await DocumentUploader.SaveAsync(
                    model.PharmacyLicenseFile, _webHostEnvironment, "pharmacy-documents", "رخصة الصيدلية");
                if (licenseError != null)
                    ModelState.AddModelError(nameof(model.PharmacyLicenseFile), licenseError);
                licenseUrl = licenseResult;

                var (identityResult, identityError) = await DocumentUploader.SaveAsync(
                    model.PharmacyIdentityFile, _webHostEnvironment, "pharmacy-documents", "صورة البطاقة أو السجل التجاري");
                if (identityError != null)
                    ModelState.AddModelError(nameof(model.PharmacyIdentityFile), identityError);
                identityUrl = identityResult;

                if (!ModelState.IsValid)
                    return View(model);
            }

            var user = new User
            {
                FullName = model.FullName.Trim(),
                Email = email,
                PhoneNumber = model.PhoneNumber?.Trim(),
                NationalId = nationalId,
                Role = requstedRole,
                CreatedAt = DateTime.UtcNow,
                EmailConfirmed = false,
                EmailVerificationToken = Guid.NewGuid().ToString("N"),
                GoogleId = string.IsNullOrWhiteSpace(model.GoogleId) ? null : model.GoogleId.Trim()
            };

            user.PasswordHash = _passwordHasher.HashPassword(user, model.Password);

            if (requstedRole == Roles.Pharmacist)
            {
                user.ManagedPharmacies.Add(new Pharmacy
                {
                    PharmacyName = model.PharmacyName!.Trim(),
                    Address = model.PharmacyAddress!.Trim(),
                    City = model.PharmacyCity!.Trim(),
                    PhoneNumber = model.PharmacyPhoneNumber!.Trim(),
                    IsVerified = false,
                    RegistrationStatus = PharmacyRegistrationStatus.Pending,
                    LicenseDocumentUrl = licenseUrl,
                    IdentityDocumentUrl = identityUrl
                });
            }

            _context.Users.Add(user);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError(string.Empty, "تعذر إنشاء الحساب. قد يكون البريد الإلكتروني أو الرقم القومي مسجلاً بالفعل.");
                return View(model);
            }

            if (requstedRole == Roles.Pharmacist)
            {
                await NotifyAdminsAsync(
                    "صيدلية جديدة بانتظار المراجعة",
                    $"تم تسجيل الصيدلية '{model.PharmacyName!.Trim()}' ورفع أوراقها. يرجى المراجعة قبل الاعتماد.",
                    "/Admin/Pharmacies");
                await _context.SaveChangesAsync();
            }

            await SendVerificationOtpAsync(user);

            TempData.Remove("GoogleSignUpId");
            TempData.Remove("GoogleSignUpEmail");
            TempData.Remove("GoogleSignUpName");

            return RedirectToAction(nameof(VerifyOtp), new { token = user.EmailVerificationToken });
        }

        // GET: /Account/GoogleLogin
        [HttpGet]
        [AllowAnonymous]
        public IActionResult GoogleLogin(string? returnUrl = null)
        {
            if (!GoogleEnabled)
            {
                TempData["LoginMessage"] = "تسجيل الدخول بـ Google غير مفعّل حالياً.";
                return RedirectToAction(nameof(Login));
            }

            var callbackUrl = Url.Action(nameof(GoogleComplete), new { returnUrl })
                ?? Url.Content("~/Account/GoogleComplete");

            return Challenge(
                new AuthenticationProperties { RedirectUri = callbackUrl },
                GoogleDefaults.AuthenticationScheme);
        }

        // GET: /Account/GoogleComplete — يستقبل النتيجة بعد ما Google يرجّع المستخدم لـ /Account/GoogleResponse
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> GoogleComplete(string? returnUrl = null)
        {
            if (!GoogleEnabled)
                return RedirectToAction(nameof(Login));

            var result = await HttpContext.AuthenticateAsync(AuthSchemes.External);

            if (!result.Succeeded || result.Principal is null)
            {
                TempData["LoginMessage"] = "تعذر تسجيل الدخول بـ Google. حاول مرة أخرى.";
                return RedirectToAction(nameof(Login));
            }

            var principal = result.Principal;
            var googleId = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value?.Trim();
            var email = principal.FindFirst(ClaimTypes.Email)?.Value?.Trim();
            var name = principal.FindFirst(ClaimTypes.Name)?.Value
                       ?? principal.FindFirst("name")?.Value
                       ?? string.Empty;

            await HttpContext.SignOutAsync(AuthSchemes.External);

            var emailVerified = principal.FindFirst("email_verified")?.Value;
            if (string.IsNullOrWhiteSpace(googleId) ||
                string.IsNullOrWhiteSpace(email) ||
                string.Equals(emailVerified, "false", StringComparison.OrdinalIgnoreCase))
            {
                TempData["LoginMessage"] = "لم نتمكن من تأكيد بيانات حساب Google. حاول مرة أخرى أو سجّل يدوياً.";
                return RedirectToAction(nameof(Login));
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.GoogleId == googleId);

            if (user is null)
            {
                // ربط حساب قديم بنفس البريد المؤكد من Google.
                user = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);
                if (user is not null)
                {
                    user.GoogleId = googleId;
                    await _context.SaveChangesAsync();
                }
            }

            if (user is null)
            {
                // مستخدم جديد: نملأ الاسم والإيميل ونطلب باقي البيانات.
                TempData["GoogleSignUpId"] = googleId;
                TempData["GoogleSignUpEmail"] = email;
                TempData["GoogleSignUpName"] = name;
                TempData["LoginMessage"] = "أكمل بياناتك لإنشاء الحساب باستخدام Google.";
                return RedirectToAction(nameof(Register));
            }

            if (!user.IsActive)
            {
                TempData["LoginMessage"] = "هذا الحساب غير نشط.";
                return RedirectToAction(nameof(Login));
            }

            if (!user.EmailConfirmed)
            {
                if (string.IsNullOrWhiteSpace(user.EmailVerificationToken))
                {
                    user.EmailVerificationToken = Guid.NewGuid().ToString("N");
                    await _context.SaveChangesAsync();
                }

                await SendVerificationOtpAsync(user);
                return RedirectToAction(nameof(VerifyOtp), new { token = user.EmailVerificationToken });
            }

            await SignInUserAsync(user, isPersistent: false);

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            return RedirectByRole(user.Role);
        }

        // GET: /Account/VerifyOtp?token=...
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> VerifyOtp(string? token)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            var model = new VerifyOtpViewModel { Token = token ?? string.Empty };

            if (string.IsNullOrWhiteSpace(token))
            {
                model.Error = "رابط التحقق غير صالح. اطلب كودًا جديدًا من صفحة تسجيل الدخول.";
                return View(model);
            }

            var user = await _context.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.EmailVerificationToken == token);

            if (user == null)
            {
                model.Error = "رابط التحقق غير صالح أو انتهت صلاحيته.";
                return View(model);
            }

            if (user.EmailConfirmed)
            {
                TempData["LoginMessage"] = "بريدك الإلكتروني مفعّل بالفعل. يمكنك تسجيل الدخول.";
                return RedirectToAction(nameof(Login));
            }

            model.MaskedEmail = MaskEmail(user.Email);
            ViewBag.DevOtp = TempData["DevOtp"] as string;
            ViewBag.OtpError = TempData["OtpError"] as string;
            ViewBag.OtpInfo = TempData["OtpInfo"] as string;

            return View(model);
        }

        // POST: /Account/VerifyOtp
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyOtp(VerifyOtpViewModel model)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.EmailVerificationToken == model.Token);

            if (user == null)
            {
                model.Error = "رابط التحقق غير صالح أو انتهت صلاحيته.";
                return View(model);
            }

            if (user.EmailConfirmed)
            {
                TempData["LoginMessage"] = "بريدك الإلكتروني مفعّل بالفعل. يمكنك تسجيل الدخول.";
                return RedirectToAction(nameof(Login));
            }

            model.MaskedEmail = MaskEmail(user.Email);

            if (!ModelState.IsValid)
                return View(model);

            if (!await _otpService.VerifyAsync(user, OtpPurposes.EmailConfirm, model.Code))
            {
                ModelState.AddModelError(nameof(model.Code), "الكود غير صحيح أو منتهي. اطلب كودًا جديدًا وحاول مرة أخرى.");
                return View(model);
            }

            user.EmailConfirmed = true;
            user.EmailVerificationToken = null;
            await _context.SaveChangesAsync();

            await SignInUserAsync(user, isPersistent: false);
            return RedirectByRole(user.Role);
        }

        // POST: /Account/ResendOtp
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendOtp(string? token)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.EmailVerificationToken == token);

            if (user == null)
            {
                TempData["OtpError"] = "رابط التحقق غير صالح. سجّل الدخول من جديد لطلب كود.";
                return RedirectToAction(nameof(Login));
            }

            if (user.EmailConfirmed)
            {
                TempData["LoginMessage"] = "بريدك الإلكتروني مفعّل بالفعل. يمكنك تسجيل الدخول.";
                return RedirectToAction(nameof(Login));
            }

            await SendVerificationOtpAsync(user);
            return RedirectToAction(nameof(VerifyOtp), new { token });
        }

        // GET: /Account/Login
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        // POST: /Account/Login
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (!ModelState.IsValid)
                return View(model);

            const string genericError = "البريد الإلكتروني أو كلمة المرور غير صحيحة.";

            var email = model.Email.Trim();
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == email);

            if (user == null)
            {
                ModelState.AddModelError(string.Empty, genericError);
                return View(model);
            }

            if (!user.IsActive)
            {
                ModelState.AddModelError(string.Empty, "هذا الحساب غير نشط.");
                return View(model);
            }

            var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, model.Password);

            if (result == PasswordVerificationResult.Failed)
            {
                ModelState.AddModelError(string.Empty, genericError);
                return View(model);
            }

            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = _passwordHasher.HashPassword(user, model.Password);
                await _context.SaveChangesAsync();
            }

            if (!user.EmailConfirmed)
            {
                if (string.IsNullOrWhiteSpace(user.EmailVerificationToken))
                {
                    user.EmailVerificationToken = Guid.NewGuid().ToString("N");
                    await _context.SaveChangesAsync();
                }

                // نفس سلوك الدخول بـ Google: أرسل كودًا جديدًا (مع احترام فترة الانتظار/الحد الساعي).
                await SendVerificationOtpAsync(user);
                return RedirectToAction(nameof(VerifyOtp), new { token = user.EmailVerificationToken });
            }

            await SignInUserAsync(user, model.RememberMe);

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            return RedirectByRole(user.Role);
        }

        // GET: /Account/AccessDenied
        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }

        // POST: /Account/Logout
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Home");
        }

        // ---------------------- Helpers ----------------------

        private void KeepGoogleSignupTempData()
        {
            TempData.Keep("GoogleSignUpId");
            TempData.Keep("GoogleSignUpEmail");
            TempData.Keep("GoogleSignUpName");
        }

        private async Task SendVerificationOtpAsync(User user)
        {
            var result = await _otpService.CreateAsync(user, OtpPurposes.EmailConfirm, user.Email);

            if (!result.Success || string.IsNullOrWhiteSpace(result.Code))
            {
                TempData["OtpError"] = result.Error ?? "تعذر إنشاء كود التحقق. حاول مرة أخرى.";
                return;
            }

            try
            {
                var body = OtpEmailTemplate.Build(user.FullName, result.Code, OtpService.ValidMinutes);
                await _emailSender.SendAsync(user.Email, "كود تفعيل حسابك في داوي", body);

                TempData["OtpInfo"] = $"أرسلنا كود تحقق إلى بريدك الإلكتروني. الكود صالح لمدة {OtpService.ValidMinutes} دقائق.";

                // في التطوير فقط: نعرض الكود في الصفحة بدل انتظار وصول البريد.
                if (_webHostEnvironment.IsDevelopment() && _emailSender is ConsoleEmailSender)
                    TempData["DevOtp"] = result.Code;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send OTP email to {Email}", user.Email);
                TempData["OtpError"] = "تعذر إرسال كود التحقق الآن. اضغط «إعادة إرسال الكود» أو حاول لاحقًا.";
            }
        }

        private static string MaskEmail(string email)
        {
            var at = email.IndexOf('@');
            if (at <= 0)
                return "***";

            var name = email[..at];
            var domain = email[(at + 1)..];
            var visible = name.Length <= 2 ? name[..1] : name[..2];

            return $"{visible}***@{domain}";
        }

        private async Task NotifyAdminsAsync(string title, string message, string? link)
        {
            var adminIds = await _context.Users
                .AsNoTracking()
                .Where(u => u.Role == Roles.Admin && u.IsActive)
                .Select(u => u.UserId)
                .ToListAsync();

            foreach (var adminId in adminIds)
            {
                await NotifyAsync(adminId, title, message, link);
            }
        }

        private Task NotifyAsync(int userId, string title, string message, string? link) =>
            _context.Notifications.AddAsync(new Notification
            {
                UserId = userId,
                Title = title,
                Message = message,
                Link = link,
                CreatedAt = DateTime.UtcNow
            }).AsTask();

        private async Task SignInUserAsync(User user, bool isPersistent)
        {
            await SignInUserAsync(user, isPersistent, user.Role);
        }

        private async Task SignInUserAsync(User user, bool isPersistent, string activeRole)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new(ClaimTypes.Name, user.FullName),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, activeRole)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties { IsPersistent = isPersistent });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SwitchMode(string mode)
        {
            var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(userIdValue, out var userId))
                return Challenge();

            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId && u.IsActive);
            if (user == null || (user.Role != Roles.Donor && user.Role != Roles.Beneficiary))
                return Forbid();

            var targetRole = mode == Roles.Donor ? Roles.Donor
                : mode == Roles.Beneficiary ? Roles.Beneficiary
                : null;
            if (targetRole == null)
                return BadRequest();

            await SignInUserAsync(user, isPersistent: false, targetRole);
            return targetRole == Roles.Donor
                ? RedirectToAction("Index", "Donation")
                : RedirectToAction("Index", "Category");
        }

        private IActionResult RedirectByRole(string role)
        {
            return role switch
            {
                Roles.Donor => RedirectToAction("Index", "Donation"),
                Roles.Pharmacist => RedirectToAction("MyPharmacies", "Pharmacy"),
                Roles.Admin => RedirectToAction("Index", "Admin"),
                Roles.Beneficiary => RedirectToAction("Index", "Category"),
                _ => RedirectToAction("Index", "Home")
            };
        }
    }
}


