namespace LiveContest.Core.Interfaces;

public interface IImageStorageService
{
    Task EnsureBucketExistsAsync(CancellationToken ct = default);
    Task UploadAsync(Stream stream, string objectKey, string contentType, CancellationToken ct = default);
    Task DeleteAsync(string objectKey, CancellationToken ct = default);
    string GetPublicUrl(string objectKey);
}
