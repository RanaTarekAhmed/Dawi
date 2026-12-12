using Dawi.Data;
using Dawi.Hubs;
using Dawi.Models;
using Dawi.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Dawi

{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllersWithViews();
            builder.Services.AddSignalR();
            builder.Services.AddSingleton<IUserIdProvider, NameIdentifierUserIdProvider>();
            builder.Services.AddScoped<INotificationService, NotificationService>();

            var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "ConnectionStrings:DefaultConnection is not configured. " +
                    "Set the ConnectionStrings__DefaultConnection environment variable on the server " +
                    "or add the connection string to appsettings.Development.json for local development.");
            }

            builder.Services.AddDbContext<DawiContext>(options => options.UseSqlServer(connectionString));

            // Data Protection keys must be persisted outside the application pool profile.
            // On MonsterASP.NET set DataProtection__KeysPath to ..\private\keys.
            var configuredKeysPath = builder.Configuration["DataProtection:KeysPath"];
            var keysPath = string.IsNullOrWhiteSpace(configuredKeysPath)
                ? builder.Environment.IsDevelopment()
                    ? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")
                    : Path.Combine(builder.Environment.ContentRootPath, "..", "private", "keys")
                : Path.IsPathRooted(configuredKeysPath)
                    ? configuredKeysPath
                    : Path.Combine(builder.Environment.ContentRootPath, configuredKeysPath);

            try
            {
                Directory.CreateDirectory(keysPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Shared hosting may not allow the configured folder. Fall back to a writable app folder
                // instead of failing to start (users will only need to sign in again after a restart).
                keysPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys");
                Directory.CreateDirectory(keysPath);
            }

            builder.Services.AddDataProtection()
                .SetApplicationName("Dawy")
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
                .SetDefaultKeyLifetime(TimeSpan.FromDays(90));

            // Password Hasher
            builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

            // EmailJS (public browser config)
            builder.Services.Configure<EmailJsOptions>(builder.Configuration.GetSection("EmailJs"));

            // Dual-Flow Pricing Engine
            builder.Services.Configure<PricingOptions>(builder.Configuration.GetSection(PricingOptions.SectionName));
            builder.Services.AddSingleton<IPricingCalculator, PricingCalculator>();

            // Multi-Gateway Payments (Stripe + Egyptian Wallets + Cash on Pickup)
            builder.Services.Configure<StripeOptions>(builder.Configuration.GetSection(StripeOptions.SectionName));
            builder.Services.Configure<EgyptianWalletOptions>(builder.Configuration.GetSection(EgyptianWalletOptions.SectionName));
            builder.Services.AddScoped<IPaymentService, StripePaymentService>();
            var stripeSecretKey = builder.Configuration["Stripe:SecretKey"];
            if (!string.IsNullOrWhiteSpace(stripeSecretKey))
                Stripe.StripeConfiguration.ApiKey = stripeSecretKey;

            // Email (OTP) — SMTP في الإنتاج، أو Console في التطوير عند عدم تهيئة SMTP.
            builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));

            var emailProvider = (builder.Configuration["Email:Provider"] ?? "Smtp").Trim();
            var smtpConfigured = !string.IsNullOrWhiteSpace(builder.Configuration["Email:Smtp:Host"])
                && !string.IsNullOrWhiteSpace(builder.Configuration["Email:Smtp:Password"]);

            var useConsoleEmail = false;
            var emailNotConfigured = false;

            if (emailProvider.Equals("Console", StringComparison.OrdinalIgnoreCase))
            {
                if (!builder.Environment.IsDevelopment())
                    throw new InvalidOperationException("Email:Provider=Console مسموح في بيئة التطوير فقط. استخدم SMTP في الإنتاج.");

                useConsoleEmail = true;
            }
            else if (emailProvider.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
            {
                if (!smtpConfigured)
                {
                    if (builder.Environment.IsDevelopment())
                    {
                        // في التطوير: نطبع الكود في اللوج ونعرضه في الصفحة بدل تعطيل التسجيل.
                        useConsoleEmail = true;
                    }
                    else
                    {
                        // لا نوقف الموقع بالكامل بسبب إعداد بريد ناقص.
                        // نسجّل تحذيرًا ونرجع خطأ واضحًا فقط عند محاولة إرسال كود التحقق.
                        emailNotConfigured = true;
                    }
                }
            }
            else
            {
                throw new InvalidOperationException($"Email:Provider غير معروف: '{emailProvider}'. استخدم Smtp أو Console.");
            }

            if (useConsoleEmail)
                builder.Services.AddScoped<IEmailSender, ConsoleEmailSender>();
            else if (emailNotConfigured)
                builder.Services.AddScoped<IEmailSender, UnconfiguredEmailSender>();
            else
                builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();

            builder.Services.AddScoped<OtpService>();

            // Google OAuth — يشتغل فقط لو ClientId/ClientSecret متهيئين.
            var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
            var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
            var googleEnabled = !string.IsNullOrWhiteSpace(googleClientId)
                && !string.IsNullOrWhiteSpace(googleClientSecret);

            // Cookie Authentication + كوكي مؤقت لنتائج الدخول الخارجي (Google).
            var authenticationBuilder = builder.Services
                .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath = "/Account/Login";
                    options.AccessDeniedPath = "/Account/AccessDenied";
                })
                .AddCookie(AuthSchemes.External, options =>
                {
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                });

            if (googleEnabled)
            {
                authenticationBuilder.AddGoogle(options =>
                {
                    options.ClientId = googleClientId!;
                    options.ClientSecret = googleClientSecret!;
                    options.SignInScheme = AuthSchemes.External;
                    options.CallbackPath =
                        builder.Configuration["Authentication:Google:CallbackPath"] ?? "/Account/GoogleResponse";
                    options.Scope.Add("email");
                    options.Scope.Add("profile");
                    options.SaveTokens = false;
                });
            }

            var app = builder.Build();

            if (useConsoleEmail)
            {
                app.Logger.LogWarning(
                    "OTP email is using the Console provider. Configure Email:Smtp:Host/UserName/Password to send real emails.");
            }

            if (emailNotConfigured)
            {
                app.Logger.LogWarning(
                    "SMTP is not configured. The site will start, but sending verification emails will fail. " +
                    "Set Email__Smtp__Host, Email__Smtp__UserName, Email__Smtp__Password and Email__From, then restart the application.");
            }

            if (!builder.Environment.IsDevelopment() &&
                string.IsNullOrWhiteSpace(builder.Configuration["Otp:Secret"]))
            {
                app.Logger.LogWarning(
                    "Otp:Secret is not configured. A temporary secret is generated at startup, so pending " +
                    "verification codes become invalid after a restart. Set the Otp__Secret environment variable.");
            }

            if (!googleEnabled)
            {
                app.Logger.LogInformation(
                    "Google sign-in is not configured. Set Authentication:Google:ClientId/ClientSecret to enable it.");
            }

            DbInitializer.Initialize(app.Services);

            // Ensure runtime upload directories exist on fresh hosting environments.
            var webRootPath = string.IsNullOrWhiteSpace(app.Environment.WebRootPath)
                ? Path.Combine(app.Environment.ContentRootPath, "wwwroot")
                : app.Environment.WebRootPath;
            Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "uploads", "aid-prescriptions"));
            Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "App_Data", "payment-receipts"));
            Directory.CreateDirectory(Path.Combine(webRootPath, "uploads"));
            Directory.CreateDirectory(Path.Combine(webRootPath, "uploads", "complaints"));
            Directory.CreateDirectory(Path.Combine(webRootPath, "uploads", "prescriptions"));
            Directory.CreateDirectory(Path.Combine(webRootPath, "uploads", "pharmacy-documents"));
            Directory.CreateDirectory(Path.Combine(webRootPath, "images", "products"));

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();

            // MapStaticAssets only serves files known at build time.
            // Uploaded files (complaint attachments, prescriptions, pharmacy documents) are added at runtime,
            // so they need the classic static files middleware to be reachable.
            app.UseStaticFiles();

            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapHub<NotificationHub>("/hubs/notifications").RequireAuthorization();

            app.MapStaticAssets();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            app.Run();
        }
    }
}
