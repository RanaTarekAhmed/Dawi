namespace Dawi.Services
{
    public sealed record PrescriptionReadResult(
        bool IsSupported,
        string Status,
        string? ExtractedText,
        IReadOnlyList<string> DetectedMedications,
        string Message);

    /// <summary>
    /// Extensibility hook for future AI OCR prescription reading and verification.
    /// </summary>
    public interface IPrescriptionReaderService
    {
        Task<PrescriptionReadResult> ReadPrescriptionAsync(
            string imagePathOrUrl,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Default placeholder implementation until an AI OCR provider is configured.
    /// </summary>
    public sealed class StubPrescriptionReaderService : IPrescriptionReaderService
    {
        public Task<PrescriptionReadResult> ReadPrescriptionAsync(
            string imagePathOrUrl,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new PrescriptionReadResult(
                IsSupported: false,
                Status: "PendingAiIntegration",
                ExtractedText: null,
                DetectedMedications: Array.Empty<string>(),
                Message: "خدمة قراءة الروشتة بالذكاء الاصطناعي قيد التجهيز وسيتم ربطها لاحقاً."));
        }
    }
}
