using LiveContest.Core.Exceptions;
using LiveContest.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace LiveContest.Infrastructure.Services;

public class ImageSharpProcessingService : IImageProcessingService
{
    private readonly long _maxBytes;
    private readonly int _maxDimension;
    private readonly int _hardLimitDimension = 8000;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/jpg", "image/png", "image/webp"
    };

    public ImageSharpProcessingService(IConfiguration config)
    {
        var maxMbStr = config["ImageProcessing:MaxSizeMB"] ?? config["ImageProcessing__MaxSizeMB"];
        var maxDimStr = config["ImageProcessing:MaxDimension"] ?? config["ImageProcessing__MaxDimension"];
        _maxBytes = int.TryParse(maxMbStr, out var mb) && mb > 0 ? mb * 1024L * 1024L : 10L * 1024L * 1024L;
        _maxDimension = int.TryParse(maxDimStr, out var dim) && dim > 0 ? dim : 4000;
    }

    public async Task<ProcessedImageResult> ProcessAsync(Stream input, string fileName, string contentType, CancellationToken ct = default)
    {
        // Validar extensión
        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(ext) && !AllowedExtensions.Contains(ext))
        {
            throw new FormatoInvalidoException("tipo_no_soportado");
        }

        // Validar contentType si viene
        if (!string.IsNullOrWhiteSpace(contentType) && !AllowedContentTypes.Contains(contentType.Trim()))
        {
            // Rechazar svg/gif etc
            if (contentType.Contains("svg", StringComparison.OrdinalIgnoreCase) ||
                contentType.Contains("gif", StringComparison.OrdinalIgnoreCase))
                throw new FormatoInvalidoException("tipo_no_soportado");
            // Para otros tipos no permitidos también rechazar
            // Pero si es octet-stream, dejar pasar a magic bytes
            if (contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                throw new FormatoInvalidoException("tipo_no_soportado");
        }

        // Copiar a memoria para validar tamaño y magic bytes y permitir seek
        using var memory = new MemoryStream();
        await input.CopyToAsync(memory, ct);
        var bytes = memory.ToArray();

        if (bytes.Length == 0)
            throw new FormatoInvalidoException("imagen_no_valida");

        if (bytes.Length > _maxBytes)
            throw new ArchivoMuyGrandeException("imagen_muy_grande");

        // Validar magic bytes
        if (!HasValidMagicBytes(bytes))
            throw new FormatoInvalidoException("imagen_no_valida");

        // Validar que sea parseable con ImageSharp
        try
        {
            var info = Image.Identify(bytes);
            if (info is null)
                throw new FormatoInvalidoException("imagen_no_valida");
        }
        catch (UnknownImageFormatException)
        {
            throw new FormatoInvalidoException("imagen_no_valida");
        }
        catch (InvalidImageContentException)
        {
            throw new FormatoInvalidoException("imagen_no_valida");
        }

        // Cargar imagen
        using var image = Image.Load(bytes);

        // Validar dimensiones hard limit
        if (image.Width > _hardLimitDimension || image.Height > _hardLimitDimension)
            throw new FormatoInvalidoException("dimension_excedida");

        if ((long)image.Width * image.Height > 16_000_000)
        {
            // Permitir pero loguear; si excede 16M, dimension_excedida si >8000 ya cubierto
            // No rechazar, downsampleará
        }

        // Strip EXIF
        image.Metadata.ExifProfile = null;
        image.Metadata.IptcProfile = null;

        // Downsample si excede _maxDimension (4000)
        if (image.Width > _maxDimension || image.Height > _maxDimension)
        {
            image.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new Size(_maxDimension, _maxDimension),
                Mode = ResizeMode.Max,
                Sampler = KnownResamplers.Bicubic
            }));
        }

        var ancho = image.Width;
        var alto = image.Height;

        var variantes = new Dictionary<string, byte[]>();

        // Variante original: max 1200 lado mayor, WebP 80
        variantes["original"] = EncodeVariant(image, 1200, 80, crop: false);

        // Variante webp: max 1200, WebP 85 (ligeramente mayor calidad)
        variantes["webp"] = EncodeVariant(image, 1200, 85, crop: false);

        // Thumb 300x300 crop centrado WebP
        variantes["thumb"] = EncodeVariant(image, 300, 80, crop: true);

        // AVIF opcional: si encoder disponible, sino no agregar (quedará null en response)
        // ImageSharp 3.x no tiene AVIF; dejamos sin generar
        // variantes["avif"] = ...

        var tamano = variantes.Values.Sum(v => (long)v.Length);
        return new ProcessedImageResult(variantes, ancho, alto, tamano, "image/webp");
    }

    private static byte[] EncodeVariant(Image image, int maxSize, int quality, bool crop)
    {
        using var clone = image.Clone(ctx =>
        {
            if (crop)
            {
                ctx.Resize(new ResizeOptions
                {
                    Size = new Size(maxSize, maxSize),
                    Mode = ResizeMode.Crop,
                    Sampler = KnownResamplers.Bicubic,
                    Position = AnchorPositionMode.Center
                });
            }
            else
            {
                if (image.Width > maxSize || image.Height > maxSize)
                {
                    ctx.Resize(new ResizeOptions
                    {
                        Size = new Size(maxSize, maxSize),
                        Mode = ResizeMode.Max,
                        Sampler = KnownResamplers.Bicubic
                    });
                }
            }
        });

        using var ms = new MemoryStream();
        var encoder = new WebpEncoder { Quality = quality, Method = WebpEncodingMethod.Default };
        clone.Save(ms, encoder);
        return ms.ToArray();
    }

    private static bool HasValidMagicBytes(byte[] bytes)
    {
        if (bytes.Length < 4) return false;

        // JPEG FF D8 FF
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return true;

        // PNG 89 50 4E 47
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return true;

        // WebP RIFF....WEBP (0-3 RIFF, 8-11 WEBP)
        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return true;

        return false;
    }
}
