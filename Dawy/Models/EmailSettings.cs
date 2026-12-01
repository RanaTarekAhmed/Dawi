namespace Dawi.Models
{
    public class EmailSettings
    {
        /// <summary>Console أو Smtp. في التطوير فقط يمكن استخدام Console.</summary>
        public string Provider { get; set; } = "Smtp";

        public string From { get; set; } = "dawiadmin@gmail.com";
        public string FromName { get; set; } = "داوي";

        public SmtpSettings Smtp { get; set; } = new();
    }

    public class SmtpSettings
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 587;
        public string UserName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool EnableSsl { get; set; } = true;
    }
}
