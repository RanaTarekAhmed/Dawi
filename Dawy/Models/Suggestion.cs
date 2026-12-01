namespace Dawi.Models
{
    public class Suggestion
    {
        public int SuggestionId { get; set; }

        public string AccessToken { get; set; } = string.Empty;

        public int? UserId { get; set; }
        public User? User { get; set; }

        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;

        public bool IsReviewed { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
