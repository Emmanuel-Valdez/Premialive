using LiveContest.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Minio;
using Minio.DataModel.Args;

namespace LiveContest.Infrastructure.Services;

public class MinioImageStorageService : IImageStorageService
{
    private readonly IMinioClient _client;
    private readonly string _bucket;
    private readonly string? _publicUrl;
    private readonly ILogger<MinioImageStorageService> _logger;

    public MinioImageStorageService(IConfiguration config, ILogger<MinioImageStorageService> logger)
    {
        _logger = logger;
        var endpoint = config["ImageStorage:Minio:Endpoint"] ?? config["MINIO_ENDPOINT"] ?? "minio:9000";
        var accessKey = config["ImageStorage:Minio:AccessKey"] ?? config["MINIO_ACCESS_KEY"] ?? "";
        var secretKey = config["ImageStorage:Minio:SecretKey"] ?? config["MINIO_SECRET_KEY"] ?? "";
        _bucket = config["ImageStorage:Minio:Bucket"] ?? config["MINIO_BUCKET"] ?? "livecontest";
        _publicUrl = config["ImageStorage:Minio:PublicUrl"] ?? config["MINIO_PUBLIC_URL"];

        // Normalize endpoint: strip scheme if present for Minio SDK
        var ep = endpoint.Trim();
        if (ep.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            ep = ep.Substring(7);
        else if (ep.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            ep = ep.Substring(8);
        ep = ep.TrimEnd('/');

        var builder = new MinioClient()
            .WithEndpoint(ep)
            .WithCredentials(accessKey, secretKey);

        // Disable SSL for internal minio:9000; if endpoint was https we should enable
        if (endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            builder = builder.WithSSL(true);
        else
            builder = builder.WithSSL(false);

        _client = builder.Build();
    }

    public async Task EnsureBucketExistsAsync(CancellationToken ct = default)
    {
        try
        {
            var existsArgs = new BucketExistsArgs().WithBucket(_bucket);
            var exists = await _client.BucketExistsAsync(existsArgs, ct);
            if (!exists)
            {
                var makeArgs = new MakeBucketArgs().WithBucket(_bucket);
                await _client.MakeBucketAsync(makeArgs, ct);
                _logger.LogInformation("Bucket {Bucket} creado", _bucket);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo verificar/crear bucket {Bucket}", _bucket);
            // No lanzar: bucket creation es best-effort en desarrollo
        }
    }

    public async Task UploadAsync(Stream stream, string objectKey, string contentType, CancellationToken ct = default)
    {
        // Ensure stream at 0
        if (stream.CanSeek)
            stream.Seek(0, SeekOrigin.Begin);

        var putArgs = new PutObjectArgs()
            .WithBucket(_bucket)
            .WithObject(objectKey)
            .WithStreamData(stream)
            .WithObjectSize(stream.CanSeek ? stream.Length : -1)
            .WithContentType(contentType ?? "image/webp");

        await _client.PutObjectAsync(putArgs, ct);
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        try
        {
            var args = new RemoveObjectArgs()
                .WithBucket(_bucket)
                .WithObject(objectKey);
            await _client.RemoveObjectAsync(args, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Fallo al borrar object {ObjectKey}", objectKey);
            throw;
        }
    }

    public string GetPublicUrl(string objectKey)
    {
        if (!string.IsNullOrWhiteSpace(_publicUrl))
        {
            var baseUrl = _publicUrl!.TrimEnd('/');
            // Si es presigned base, construir url directa (sin firma) para MVP
            // Alternativa presigned: requeriría async; aquí retornamos directa
            return $"{baseUrl}/{_bucket}/{objectKey}";
        }

        return $"/images/{objectKey}";
    }
}
