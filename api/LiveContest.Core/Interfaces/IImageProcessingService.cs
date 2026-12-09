namespace LiveContest.Core.Interfaces;

public record ProcessedVariant(string Key, byte[] Data, string ContentType);

public record ProcessedImageResult(
    Dictionary<string, byte[]> Variantes,
    int Ancho,
    int Alto,
    long TamanoBytes,
    string MimeType);

public interface IImageProcessingService
{
    Task<ProcessedImageResult> ProcessAsync(Stream input, string fileName, string contentType, CancellationToken ct = default);
}
