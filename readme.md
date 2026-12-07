# 💊 Dawy — Surplus Medicine Donation & Pharmacy Inspection Platform

> **Dawy** is a full-stack **ASP.NET Core MVC (.NET 10)** web application designed to reduce pharmaceutical waste by connecting individuals who have valid surplus medicines with patients in need — safely mediated through a network of **verified partner pharmacies** and overseen by system administrators.
<img width="1470" height="763" alt="image" src="https://github.com/user-attachments/assets/d5270f4d-de5a-42af-9b77-7a819fbd1b9c" />

Website Link: https://dawi.runasp.net/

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
├── appsettings.json   # Non-secret defaults only (secrets come from env vars / user-secrets)
└── .gitignore         # Excludes build output, IDE files, runtime uploads, and local secrets
```

---

## 🚀 Getting Started (Local Development)

1. **Clone the repository:**
   ```bash
   git clone https://github.com/RanaTarekAhmed/Dawi.git
   cd Dawi/Dawy
   ```
2. **Configure the database connection:**
   `appsettings.json` intentionally contains **no connection string**. For local development, edit the generic value in
   `appsettings.Development.json` to match your SQL Server instance, or keep it out of the file entirely:
   ```bash
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SERVER;Database=DawyDb;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True;"
   ```
3. **Configure the administrator (local only):**
   Admin credentials are never hard-coded. Set them with user-secrets:
   ```bash
   dotnet user-secrets set "Admin:Email" "you@example.com"
   dotnet user-secrets set "Admin:Password" "A-Strong-Password"
   ```
4. **Run the application:**
   Open `Dawy.slnx` in Visual Studio and press `F5` (or run `dotnet run`).
   `DbInitializer` automatically applies pending EF Core migrations and creates the administrator from the configured
   `Admin:Email` / `Admin:Password`.

   When `ASPNETCORE_ENVIRONMENT=Development` **and** `SeedDemoData=true`, the following demo accounts are also created:

| Role | Email | Password |
| :--- | :--- | :--- |
| **Pharmacist** | `pharmacist.demo@dawi.com` | `Demo@123` |
| **Donor** | `donor.demo@dawi.com` | `Demo@123` |
| **Beneficiary** | `beneficiary.demo@dawi.com` | `Demo@123` |

> Demo data is disabled by default and must never be enabled in Production.

---

## ☁️ Deployment on MonsterASP.NET

MonsterASP.NET supports **.NET 10**, **SQL Server 2025**, Web Deploy, FTP/SFTP, ZIP deploy, and WebSockets/SignalR.
All secrets (connection string, admin credentials, SMTP password, OTP secret) are supplied through the hosting
control panel, **not** through files in this repository.

### 1) Create the website and database

1. Create a website in the MonsterASP.NET Control Panel (free plan is enough to start).
2. Create an **MSSQL** database on the same plan as the website.
3. Open **Databases → your database → Users → Connection string** and copy the **Local access** connection string.
   The local string is the one the hosted website must use (the remote string is for your PC only).

### 2) Add environment variables

In the Control Panel open **Websites → your website → Scripting → Environment variables** and add:

| Name | Value / notes |
| :--- | :--- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__DefaultConnection` | The **Local access** MSSQL connection string from step 1 |
| `Admin__Email` | The administrator email address |
| `Admin__Password` | A strong password (minimum 8 characters) |
| `Admin__FullName` | Optional — defaults to `مدير داوي` |
| `Admin__PhoneNumber` | Optional — defaults to `01000000000` |
| `Admin__NationalId` | Optional — must be a unique 14-digit value if provided |
| `Admin__SyncPasswordOnStartup` | Optional — set to `true` only while resetting the admin password |
| `Otp__Secret` | A long random string used to hash email OTP codes |
| `Email__Provider` | `Smtp` |
| `Email__From` | The sender address, for example `noreply@yourdomain.com` |
| `Email__Smtp__Host` | SMTP server host |
| `Email__Smtp__Port` | `587` (STARTTLS) or `465` (SSL/TLS) |
| `Email__Smtp__UserName` | SMTP login |
| `Email__Smtp__Password` | SMTP password / app password |
| `Email__Smtp__EnableSsl` | `true` |
| `DataProtection__KeysPath` | `..\private\keys` |

Optional integrations (only if you use them):

| Name | Notes |
| :--- | :--- |
| `Authentication__Google__ClientId` / `Authentication__Google__ClientSecret` | Enables the Google sign-in button |
| `EmailJs__PublicKey`, `EmailJs__ServiceId`, `EmailJs__TemplateId`, `EmailJs__AdminEmail` | Enables browser-side complaint/suggestion emails |
| `SeedDemoData` | Keep `false` (or omit) in Production |

After adding or changing a variable, click **Restart application**.

### 3) Administrator email and password (server-only)

The admin account is created **on the first application start** from `Admin__Email` and `Admin__Password`.
The password is stored in the database as a salted hash — the plain password is never stored in the repository or
in the database.

- To change the admin password later, update `Admin__Password` in the Control Panel, set
  `Admin__SyncPasswordOnStartup=true`, restart the app once, then set `Admin__SyncPasswordOnStartup=false`.
- If `Admin__Email` / `Admin__Password` are missing, the application still runs but logs a warning and does not create
  an admin account.
- The old hard-coded `admin@dawi.com` account and the demo accounts are no longer created in Production.
- **Upgrading an existing database:** the old `admin@dawi.com` / demo rows may still exist. Delete or deactivate them
  in SQL Server before going live.

### 4) Publish

**Option A — Visual Studio (recommended):**

1. In the Control Panel open **Websites → your website → Deploy** and enable **WebDeploy**.
2. Download the `.publishSettings` file.
3. In Visual Studio right-click the `Dawy` project → **Publish** → **Import profile** → select the downloaded file → **Publish**.
   Web Deploy uploads only changed files and restarts the site automatically.

**Option B — FTP / ZIP:**

```bash
dotnet publish Dawy/Dawy.csproj -c Release -o ./publish
```

Upload the **contents** of `./publish` (not the folder itself) to the website root over FTP/SFTP or as a ZIP.
`appsettings.Development.json` is excluded from publish automatically.

### 5) First start and checks

- `DbInitializer` applies pending EF Core migrations automatically. If your database user cannot create tables, apply
  the migrations manually with `dotnet ef database update` using the database's **remote** connection string.
- Sign in with the admin email/password configured in step 2.
- Allow write access to `wwwroot/uploads` so prescriptions, complaints, and pharmacy documents can be saved.
- SignalR works over WebSockets and needs no extra configuration on MonsterASP.NET.
- Data Protection keys are persisted under `private/keys` so users stay signed in across restarts.
- Check **Control Panel → Monitoring → Application logs** if the site shows HTTP 500.

> **Never** put real passwords, SMTP keys, connection strings, or the OTP secret in `appsettings.json`.
> Use the Control Panel environment variables (or `dotnet user-secrets` locally) instead.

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

### 2. Fill the configuration

Locally, fill the `EmailJs` section in `appsettings.Development.json` (or user-secrets). On MonsterASP.NET use the
environment variables `EmailJs__PublicKey`, `EmailJs__ServiceId`, `EmailJs__TemplateId`,
`EmailJs__ComplaintTemplateId`, `EmailJs__SuggestionTemplateId`, `EmailJs__ReplyTemplateId`, and `EmailJs__AdminEmail`.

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
- Leave the section empty to keep the offline fallback behavior. The repository ships it empty.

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
3. Configure it locally through `dotnet user-secrets` (or `appsettings.Development.json`), and on the server through
   environment variables (`Email__Smtp__Host`, `Email__Smtp__UserName`, `Email__Smtp__Password`, `Otp__Secret`, …):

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

> **Never commit real credentials.** `appsettings.json` ships with empty SMTP and OTP values. Locally use `dotnet user-secrets`; in Production use the MonsterASP.NET environment variables (`Email__Smtp__Password`, `Otp__Secret`). If SMTP is missing in Production, the site still starts but shows a clear error when it tries to send a verification code. If `Otp:Secret` is missing, a temporary secret is generated and pending codes become invalid after a restart, so it should always be configured.

### Development fallback

With `Email:Provider = Smtp` but empty SMTP values (or `Email:Provider = Console`) in the **Development** environment, no email is sent. The OTP appears in a yellow alert on `/Account/VerifyOtp` and in the application log, so the flow can be tested end-to-end offline. This fallback is disabled in Production. On this machine real Gmail SMTP is configured via user-secrets, so Development sends a real email and no code is displayed on the page.

---

## 🏢 Organization, Supervision & Team

- **Organization:** YAT Learning solution https://www.yatlearning.com/
- **Instructor:** Eng. Ayed Ali https://www.linkedin.com/in/ayed-ali/

### Team Members
- Keroles Aziz
- Rana Tarek
- Abdelrahman Hamed
- Rahma Eprahim
- Youssef Mohamed 
- Rodyna Essam
