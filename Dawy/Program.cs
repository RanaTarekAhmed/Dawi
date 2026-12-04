using Dawi.Data;
using Dawi.Hubs;
using Dawi.Models;
using Dawi.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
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

            builder.Services.AddDbContext<DawiContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

            // Password Hasher
            builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

            // EmailJS (public browser config)
            builder.Services.Configure<EmailJsOptions>(builder.Configuration.GetSection("EmailJs"));

            // Dual-Flow Pricing Engine & AI Prescription Reader Stub
            builder.Services.Configure<PricingOptions>(builder.Configuration.GetSection(PricingOptions.SectionName));
            builder.Services.AddSingleton<IPricingCalculator, PricingCalculator>();
            builder.Services.AddScoped<IPrescriptionReaderService, StubPrescriptionReaderService>();

            // Email (OTP) — SMTP في الإنتاج، أو Console في التطوير عند عدم تهيئة SMTP.
            builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));

            var emailProvider = (builder.Configuration["Email:Provider"] ?? "Smtp").Trim();
            var smtpConfigured = !string.IsNullOrWhiteSpace(builder.Configuration["Email:Smtp:Host"])
                && !string.IsNullOrWhiteSpace(builder.Configuration["Email:Smtp:Password"]);

            var useConsoleEmail = false;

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
                    if (!builder.Environment.IsDevelopment())
                        throw new InvalidOperationException("SMTP غير مهيأ. املأ Email:Smtp:Host وUserName وPassword قبل التشغيل في الإنتاج.");

                    // في التطوير: نطبع الكود في اللوج ونعرضه في الصفحة بدل تعطيل التسجيل.
                    useConsoleEmail = true;
                }
            }
            else
            {
                throw new InvalidOperationException($"Email:Provider غير معروف: '{emailProvider}'. استخدم Smtp أو Console.");
            }

            if (useConsoleEmail)
                builder.Services.AddScoped<IEmailSender, ConsoleEmailSender>();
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
