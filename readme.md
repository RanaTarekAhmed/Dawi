# 💊 Dawy — Surplus Medicine Donation & Pharmacy Inspection Platform

> **Dawy** is a full-stack **ASP.NET Core MVC (.NET 10)** web application designed to reduce pharmaceutical waste by connecting individuals who have valid surplus medicines with patients in need — safely mediated through a network of **verified partner pharmacies** and overseen by system administrators.

---

## 🎯 Project Overview & Problem Statement

Large quantities of valid, unused medicines are wasted in households every day, while many patients struggle to afford essential treatments. However, direct peer-to-peer medicine exchange poses serious health risks due to potential expiration, improper storage, or controlled substances.

**Dawy** solves this by introducing **verified partner pharmacies** as a trusted medical intermediary:
1. **Donors** submit surplus medicines/medical supplies with photos and select a verified partner pharmacy.
2. **Pharmacists** physically inspect each donation (checking expiry, seal integrity, and storage) and either approve it or reject it with a documented reason.
3. Only **approved, in-stock, non-expired** items appear in the public catalog for **Beneficiaries** to browse and request (with a mandatory prescription upload for medicines).
4. **Pharmacists** schedule pickup dates and optional handling fees, **Beneficiaries** complete payment, and **Pharmacists** confirm final delivery.
5. **Admins** verify partner pharmacies, manage users and roles, moderate donations, and monitor all sensitive actions via **Audit Logs**.

---

## 👥 User Roles & Permissions (RBAC)

| Role | Responsibilities & Permissions |
| :--- | :--- |
| **Donor (`Donor`)** | Submit new donations (medicines, vitamins, medical supplies/devices), track donation statuses, and cancel pending donations before inspection. |
| **Pharmacist (`Pharmacist`)** | Register and manage pharmacies, inspect incoming donations (approve with verified quantity or reject with reason), review beneficiary requests & prescriptions, schedule pickups, and confirm delivery. |
| **Beneficiary (`Beneficiary`)** | Browse, search, and filter the public catalog, request medicines with prescription uploads, track or cancel requests, and pay scheduled collection fees. |
| **Admin (`Admin`)** | View platform-wide KPIs, manage user accounts/roles/activation status, verify or revoke partner pharmacies, moderate donations, review audit logs, and handle complaints/suggestions. |

---

## 🛡️ Security & Medical Safety Highlights

- **Medical Safety Guardrails:** Blocks cold-chain and controlled items (e.g., insulin, vaccines, narcotics), enforces a minimum 3-month remaining shelf life on donations, auto-rejects expired items during inspection, and requires prescription uploads for medicines.
- **Race-Condition Protection:** Stock deduction on requests runs inside a database transaction (`BeginTransactionAsync`) using atomic `ExecuteUpdateAsync` (`Quantity >= RequestedQuantity`), preventing negative stock under concurrent requests.
- **Authentication & Authorization:** `Cookie Authentication` with `IPasswordHasher<User>` (with automatic rehashing), unique `Email` and 14-digit `NationalId` constraints, strict `[Authorize(Roles = ...)]` enforcement, and `[ValidateAntiForgeryToken]` CSRF protection.
- **Email Verification OTP:** Registration requires a 6-digit email code before sign-in. Codes are HMAC-SHA256 hashed, expire after 10 minutes, allow 5 attempts, enforce a 60-second resend cooldown, and are single-use. See [Email Verification (OTP)](#-email-verification-otp-at-registration).
- **Accountability & Notifications:** Automatic internal `Notifications` across workflow transitions and `AuditLogs` recording administrative and inspection actions.

---

## 🛠️ Tech Stack

- **Backend:** ASP.NET Core MVC (`.NET 10.0`), C#
- **Database & ORM:** SQL Server, Entity Framework Core `10.0.14` (Code-First Migrations & Fluent API)
- **Authentication:** Cookie Authentication + Role-Based Access Control (RBAC)
- **Frontend:** Razor Views (`.cshtml`), Bootstrap 5, Bootstrap Icons, Cairo Arabic RTL UI
- **Email Delivery:** MailKit `4.18.2` (server-side SMTP for OTP); EmailJS (browser) for complaint/suggestion notifications

---

## 🗄️ Database Schema (9 Core Tables)

1. **`Users`** — Accounts, hashed passwords, roles, unique 14-digit `NationalId`, and `IsActive` status.
2. **`Pharmacies`** — Partner pharmacy profiles, verification flag (`IsVerified`), and pharmacist ownership.
3. **`Products`** — Donated medicines/supplies, quantity, `DateOnly` expiry date, status, image URL, and rejection reason.
4. **`Requests`** — Beneficiary requests, prescription image URL, requested quantity (`CHECK > 0`), status, scheduled `CollectionDate`, `FeeAmount`, `IsPaid`, and `CollectedAt`.
5. **`Notifications`** — Per-user notifications with read tracking (`IsRead`) and deep links.
6. **`AuditLogs`** — Immutable audit trail of user/admin actions, target entities, and timestamps.
7. **`Complaints`** — Complaint tickets with a unique reference number, private access token, optional attachment, status, admin reply, and email-sent timestamp.
8. **`Suggestions`** — User suggestions with type, text, and a reviewed flag.
9. **`OtpCodes`** — Single-use, hashed email verification codes with purpose, expiry, attempts, and consumption timestamp.

---

## 📁 Project Structure

```text
Dawy/
├── Controllers/       # Account, Admin, Audit, Category, Collection, Donation, Home, Inspection, Notification, Payment, Pharmacy, Profile, Request, Support
├── Data/              # DawiContext.cs & DbInitializer.cs
├── Migrations/        # EF Core Code-First Migrations
├── Models/            # Entities & Status/Role constants
├── ViewModels/        # Login, Register, Product, Request, EditProfile ViewModels
├── Views/             # Arabic RTL Razor Views organized by module
├── wwwroot/           # Static assets (CSS, JS, Images, Uploaded Products & Prescriptions)
├── Program.cs         # Service registration, middleware pipeline, and DB seeding
└── appsettings.json   # Database connection string configuration
```

---

## 🚀 Getting Started

1. **Clone the repository:**
   ```bash
   git clone https://github.com/RanaTarekAhmed/Dawi.git
   cd Dawi/Dawy
   ```
2. **Configure the database connection:**
   Open `appsettings.json` and set `ConnectionStrings:DefaultConnection` to match your local SQL Server instance.
3. **Run the application:**
   Open `Dawy.slnx` in Visual Studio and press `F5` (or run `dotnet run`).
   `DbInitializer` automatically applies pending EF Core migrations and seeds the following demo accounts:

| Role | Email | Password |
| :--- | :--- | :--- |
| **Admin** | `admin@dawi.com` | `Admin@123` |
| **Pharmacist** | `pharmacist.demo@dawi.com` | `Demo@123` |
| **Donor** | `donor.demo@dawi.com` | `Demo@123` |
| **Beneficiary** | `beneficiary.demo@dawi.com` | `Demo@123` |

---

## 📨 Support Center (الشكاوى / الاستفسارات / المقترحات)

Public pages live under `/Support` and are linked from the footer:

- **الشكاوى (`/Support/Complaints`)** — name, email, optional phone, complaint type, details, and an optional attachment (PDF/JPG/PNG, max 5 MB). After submitting, the user receives a reference such as `CMP-261130-2783`. A private `AccessToken` protects the confirmation page. Tracking (`/Support/TrackComplaint`) auto-fills the reference: signed-in users get their account complaints (newest first) and a dropdown when they have more than one; guests keep a browser-local list (up to 10) with the same picker, and can still track manually with the reference **and** the email used at submission.
- **الاستفسارات (`/Support/Inquiries`)** — searchable Arabic FAQ accordion. Update the question/answer list in `Views/Support/Inquiries.cshtml`.
- **المقترحات (`/Support/Suggestions`)** — name, email, suggestion type, and details, followed by an animated thank-you page.

**Admin workflow** (`/Admin/Complaints`, `/Admin/Suggestions`):

- Filter/search complaints, change status (`قيد الانتظار` / `قيد المراجعة` / `تم الحل` / `مرفوضة`), and write a reply.
- Saving a reply redirects to `/Admin/SendComplaintReply/{id}`, which emails the reply through EmailJS and marks `ReplyEmailSentAt` to prevent duplicate sends.
- Suggestions can be searched, filtered by review state, opened, and marked as reviewed.
- New complaints/suggestions also create in-app notifications for admins.

> Attachments are stored in `wwwroot/uploads/complaints`. The app uses both `MapStaticAssets()` (build-time assets) and `UseStaticFiles()` so files uploaded at runtime are served correctly.

---

## ✉️ EmailJS Configuration (Complaint & Suggestion Delivery)

EmailJS sends mail **from the browser** after the record is saved in SQL Server. When it is not configured (or the request fails), the UI falls back gracefully to “محفوظ لدى الإدارة” and the admin can still read and reply from the dashboard — nothing is lost.

### 1. Create the EmailJS service

1. Sign in at <https://www.emailjs.com/>.
2. Add an email service connected to **`dawiadmin@gmail.com`** (for example, a Gmail service).
3. Create templates for complaints, suggestions, and admin replies (one shared template also works).

### 2. Fill `appsettings.json`

```json
"EmailJs": {
  "PublicKey": "YOUR_PUBLIC_KEY",
  "ServiceId": "YOUR_SERVICE_ID",
  "TemplateId": "FALLBACK_TEMPLATE_ID",
  "ComplaintTemplateId": "COMPLAINT_TEMPLATE_ID",
  "SuggestionTemplateId": "SUGGESTION_TEMPLATE_ID",
  "ReplyTemplateId": "REPLY_TEMPLATE_ID",
  "AdminEmail": "dawiadmin@gmail.com"
}
```

- `PublicKey` and `ServiceId` are public and safe to ship to the browser.
- `TemplateId` is used when a specific template ID is empty.
- Leave the section empty to keep the offline fallback behavior.

### 3. Template variables

Use these placeholders in the EmailJS template. At minimum, set **To Email** to `{{to_email}}`, **Subject** to `{{subject}}`, and the body to include `{{message}}`.

| Variable | Complaint | Suggestion | Admin reply |
| :--- | :--: | :--: | :--: |
| `to_email`, `to_name` | ✅ | ✅ | ✅ |
| `from_name`, `from_email`, `reply_to` | ✅ | ✅ | ✅ |
| `subject`, `message`, `page` | ✅ | ✅ | ✅ |
| `reference`, `complaint_type`, `phone` | ✅ | — | ✅ (`reference`, `complaint_type`) |
| `suggestion_type` | — | ✅ | — |
| `status` | — | — | ✅ |

Recommended template filter: allow sending only when `page` is one of `الشكاوى`, `المقترحات`, or `رد إدارة داوي`, to avoid accidental duplicate sends.

---

## 🔐 Email Verification (OTP) at Registration

New accounts are created **unconfirmed** and cannot sign in until a 6-digit code sent to their email is verified. This is **free, fast, and secure** — no paid SMS gateway is required.

### Why email and not SMS?

There is no reliable **free** SMS provider that delivers to Egyptian mobile numbers. Paid providers (Twilio, etc.) require a budget and business verification. Email via SMTP has a generous free tier (Gmail: 500 emails/day) and is sufficient for account activation. If a free SMS option becomes available later, it can be added behind the same OTP service.

### How it works

1. Registration creates the user with `EmailConfirmed = false` and a random `EmailVerificationToken` (GUID, used in the URL instead of the user ID).
2. A 6-digit OTP is generated with `RandomNumberGenerator` and stored as an **HMAC-SHA256 hash** (the plain code is never stored in the database).
3. The code is emailed via SMTP (MailKit). In Development, when SMTP is not configured, the code is printed to the console and shown directly on the verification page so you can test without real email.
4. The user enters the code at `/Account/VerifyOtp?token=...`. On success, the user is marked confirmed and signed in immediately.
5. Login blocks unconfirmed users and redirects them to the verification page.

**Security limits:** 10-minute expiry, max 5 wrong attempts, 60-second resend cooldown, max 5 codes per hour, single-use codes, and constant-time hash comparison.

Existing users (created before this feature) were backfilled to `EmailConfirmed = 1` by migration `AddEmailOtpVerification`, so they can log in without any extra step. Demo seed users are created already confirmed.

### SMTP configuration (required for Production)

`EmailJS` is **not** used for OTP — it sends from the browser and would expose the code. OTP uses server-side SMTP instead.

**Gmail (free — configured and tested):**

1. Enable 2-Step Verification on your Google account.
2. Generate a **16-character App Password** at <https://myaccount.google.com/apppasswords> (this is not your normal Gmail password).
3. Configure `appsettings.json` (or use `dotnet user-secrets` locally — see the note below):

```json
"Email": {
  "Provider": "Smtp",
  "From": "your-address@gmail.com",
  "FromName": "داوي",
  "Smtp": {
    "Host": "smtp.gmail.com",
    "Port": 587,
    "UserName": "your-address@gmail.com",
    "Password": "YOUR_16_CHAR_APP_PASSWORD",
    "EnableSsl": true
  }
},
"Otp": { "Secret": "a-long-random-secret-string" }
```

> **Never commit real credentials.** On this machine the working Gmail values are stored in `dotnet user-secrets` (loaded automatically in Development). For deployment, use environment variables or a secret manager for `Email:Smtp:Password` and `Otp:Secret`. If SMTP is missing in Production, the app refuses to start instead of silently sending nothing.

### Development fallback

With `Email:Provider = Smtp` but empty SMTP values (or `Email:Provider = Console`) in the **Development** environment, no email is sent. The OTP appears in a yellow alert on `/Account/VerifyOtp` and in the application log, so the flow can be tested end-to-end offline. This fallback is disabled in Production. On this machine real Gmail SMTP is configured via user-secrets, so Development sends a real email and no code is displayed on the page.

---

## 🔵 Google Sign-In (اختياري)

زر **«تسجيل الدخول / المتابعة بحساب Google»** يظهر في صفحتي الدخول والتسجيل فقط عند تهيئة Client ID و Client Secret. يعمل مع نفس منظومة الـ OTP — Google لا يتخطى تأكيد الإيميل.

### السلوك

- **دخول:** لو الحساب مرتبط بـ Google (أو إيميله مطابق لإيميل Google الموثّق)، يتم تسجيل الدخول مباشرة. لو الإيميل غير مؤكد، يُرسل كود OTP ويُفتح `/Account/VerifyOtp`.
- **تسجيل جديد:** Google يملأ الاسم والإيميل فقط، ثم **لازم تكمل باقي البيانات** (الرقم القومي 14 رقم، الهاتف، نوع الحساب، كلمة المرور، وأوراق الصيدلية إن وُجدت). بعدها يُرسل كود OTP كالمعتاد ويتم التفعيل.
- الإيميل القادم من Google هو المعتمد ولا يمكن تغييره في نموذج التسجيل.

### الإعداد

1. افتح <https://console.cloud.google.com/> → أنشئ مشروعًا → **APIs & Services → OAuth consent screen** → املأ البيانات واختبر مستخدمين (Test users).
2. **Credentials → Create Credentials → OAuth client ID** → نوع **Web application**.
3. أضف **Authorized redirect URI** (واحد للفريق كله):
   ```
   https://localhost:7112/Account/GoogleResponse
   ```
   - للإنتاج: `https://your-domain/Account/GoogleResponse`
   - كل المطورين يستخدمون نفس العنوان من `Properties/launchSettings.json`، فمفيش حاجة لإضافة URIs إضافية.
4. خزّن القيم (لا تضع السر في git):

```bash
dotnet user-secrets set "Authentication:Google:ClientId" "YOUR_CLIENT_ID" --project Dawy.csproj
dotnet user-secrets set "Authentication:Google:ClientSecret" "YOUR_CLIENT_SECRET" --project Dawy.csproj
```

> `Authentication:Google:CallbackPath` قابل للضبط من الإعدادات (الافتراضي `/Account/GoogleResponse`). غيّره فقط لو التطبيق متحط تحت path مختلف.

### شغل الفريق / أكتر من جهاز

- **عنوان التطوير موحّد للجميع:** `https://localhost:7112` (موجود في `Properties/launchSettings.json`)، وبالتالي يكفي URI واحد في Google Console:
  ```
  https://localhost:7112/Account/GoogleResponse
  ```
  ≡ أي حد بيشغّل المشروع من Visual Studio أو `dotnet run` هيروح على نفس العنوان. **ما تستخدموش `--urls` بمنفذ تاني** عشان Google هيقلّك redirect URI mismatch.
- لو المتصفح عرض تحذير شهادة HTTPS، نفّذ مرة واحدة على كل جهاز:
  ```bash
  dotnet dev-certs https --trust
  ```
- كل مطور يحفظ **نفس** Client ID / Client Secret في user-secrets بتاع جهازه (أو Environment Variables). السر ما يتكتبش في git.
- **مهم للـ OTP:** لو أكتر من جهاز/نسخة بتستخدم نفس قاعدة البيانات، لازم `Otp:Secret` يكون **نفس القيمة** عند الكل. لو مختلف، الكود اللي جهاز بيولّده مش هيتم التحقق منه على جهاز تاني:
  ```bash
  dotnet user-secrets set "Otp:Secret" "SHARED_SECRET_VALUE" --project Dawy.csproj
  ```
- كمان كل جهاز لازم يهيّئ SMTP (أو يستخدم `Email:Provider=Console` للتطوير عشان الكود يظهر في الصفحة). إعدادات Gmail موجودة في user-secrets على الجهاز ده، مش في git.

ملاحظة: الدخول اليدوي لحساب غير مؤكد بيرسل كود OTP جديد كمان (زي الدخول بـ Google)، مع احترام فترة الانتظار 60 ثانية وحد 5 أكواد في الساعة.

Migration `AddGoogleSignIn` تضيف عمود `GoogleId` وفهرس فريد عليه (للحسابات المرتبطة فقط).

---

## 🚀 ملاحظات النشر على هوست (Production)

`launchSettings.json` و`user-secrets` للتطوير فقط ولا يتبعتوا مع النشر. على الهوست لازم تضبط:

1. في Google Console أضف **Authorized redirect URI** للدومين الفعلي:
   ```
   https://your-domain.com/Account/GoogleResponse
   ```
   (سيب URI الخاص بالتطوير لو محتاجينه، أو احذفه).
2. اضبط Environment Variables على الهوست (أو Secret Store بتاع المنصة) — **بالنقطة المزدوجة `__` بدل `:`**:
   ```
   ASPNETCORE_ENVIRONMENT=Production
   ConnectionStrings__DefaultConnection=Server=...;Database=DawyDb;...
   Authentication__Google__ClientId=...
   Authentication__Google__ClientSecret=...
   Otp__Secret=SHARED_SECRET_VALUE
   Email__Provider=Smtp
   Email__From=...
   Email__Smtp__Host=...
   Email__Smtp__Port=587
   Email__Smtp__UserName=...
   Email__Smtp__Password=...
   Email__Smtp__EnableSsl=true
   ```
   > `appsettings.json` فيه connection string محلي (`.\SQL2025`) — لازم يتغطّى على الهوست بالقيمة المذكورة أعلاه.
3. الدومين لازم HTTPS، وعنوان Google لازم يتطابق بالظبط مع اللي في Console.
4. لو التطبيق وراء Reverse Proxy (IIS / nginx / Azure App Service)، تأكد إنه بيمرّر `X-Forwarded-Proto` و`X-Forwarded-Host`، وإلا التطبيق هيبني الـ callback بـ `http://internal:5000/...` وهيحصل redirect URI mismatch.

لو حابب أضيف `UseForwardedHeaders()` جوه `Program.cs` عشان حالة الـ proxy، قوللي نوع الهوست وأعدّلها لك.

---

## 🏢 Organization, Supervision & Team

- **Organization:** YAT
- **Instructor:** Eng. Ayed Ali

### Team Members
- Keroles
- Rana
- Abdelrahman
- Rahma
- Youssef
- Rodyna
