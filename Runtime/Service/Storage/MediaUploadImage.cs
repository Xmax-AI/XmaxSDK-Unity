//
//  MediaUploadImage.cs
//  XmaxSDK
//
//  Author: 翁跃庭 (Yueting Weng)
//  GitHub: https://github.com/XingMai/XmaxSDK-Unity
//
//  Copyright (c) 2026 XMAX.AI PTE. LTD.
//

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Xmax.SDK
{
    /// <summary>Prepares an upright, opaque JPEG for image upload.</summary>
    internal static class MediaUploadImage
    {

        /// <summary>The maximum compressed image area in pixels.</summary>
        private const int MaximumPixels = 1080 * 1920;

        /// <summary>The JPEG encoder quality.</summary>
        private const int JpegQuality = 90;

        /// <summary>Loads an encoded image and returns its compressed bytes before transfer.</summary>
        internal static async Task<StorageUploadSource> PrepareAsync(
            StorageUploadSource source,
            string contentType,
            CancellationToken cancellationToken
        )
        {
            if (contentType != "image/jpeg" && contentType != "image/png")
                throw new XmaxException(
                    XmaxErrorCode.MediaError,
                    "JPEG compression accepts PNG and JPEG images. Use compression: false to upload this format as-is."
                );
            if (source.ByteCount > int.MaxValue)
                throw new XmaxException(
                    XmaxErrorCode.MediaError,
                    "Image is too large to decode for compression."
                );

            var data = source.Data ?? await Task.Run(
                () => File.ReadAllBytes(source.FilePath),
                cancellationToken
            );
            cancellationToken.ThrowIfCancellationRequested();

            var texture = new Texture2D(
                2,
                2,
                TextureFormat.RGBA32,
                false
            );
            try
            {
                if (!ImageConversion.LoadImage(
                    texture,
                    data
                ))
                    throw new XmaxException(
                        XmaxErrorCode.MediaError,
                        "Failed to decode image for upload."
                    );

                var sourceWidth = texture.width;
                var sourceHeight = texture.height;
                var pixels = texture.GetPixels32();
                var transformed = await Task.Run(
                    () => Transform(
                        pixels,
                        sourceWidth,
                        sourceHeight,
                        contentType == "image/jpeg" ? ReadJpegOrientation(data) : 1,
                        cancellationToken
                    ),
                    cancellationToken
                );
                cancellationToken.ThrowIfCancellationRequested();

                if (!texture.Reinitialize(
                    transformed.Width,
                    transformed.Height,
                    TextureFormat.RGBA32,
                    false
                ))
                    throw new XmaxException(
                        XmaxErrorCode.MediaError,
                        "Failed to allocate the resized upload image."
                    );
                texture.SetPixels32(transformed.Pixels);

                var jpeg = ImageConversion.EncodeToJPG(
                    texture,
                    JpegQuality
                );
                if (jpeg == null || jpeg.Length == 0)
                    throw new XmaxException(
                        XmaxErrorCode.MediaError,
                        "Failed to encode JPEG for upload."
                    );

                return StorageUploadSource.FromData(jpeg);
            }
            finally
            {
                Object.Destroy(texture);
            }
        }

        /// <summary>Applies EXIF orientation and samples onto white at the required output area.</summary>
        private static (Color32[] Pixels, int Width, int Height) Transform(
            Color32[] source,
            int sourceWidth,
            int sourceHeight,
            int orientation,
            CancellationToken cancellationToken
        )
        {
            var transpose = orientation >= 5;
            var orientedWidth = transpose ? sourceHeight : sourceWidth;
            var orientedHeight = transpose ? sourceWidth : sourceHeight;
            var scale = Math.Min(1, Math.Sqrt(MaximumPixels / ((double)orientedWidth * orientedHeight)));
            var width = Math.Max(1, Math.Min(MaximumPixels, (int)(orientedWidth * scale)));
            var height = Math.Max(1, Math.Min(MaximumPixels / width, (int)(orientedHeight * scale)));
            var pixels = new Color32[width * height];

            // Map output axes to the original bottom-up Unity pixel array.
            var stepX = transpose ? sourceWidth : 1;
            var stepY = transpose ? 1 : sourceWidth;
            var flipX = orientation is 2 or 3 or 5 or 8;
            var flipY = orientation is 3 or 4 or 5 or 6;
            var origin = (flipX ? (orientedWidth - 1) * stepX : 0) +
                (flipY ? (orientedHeight - 1) * stepY : 0);
            if (flipX) stepX = -stepX;
            if (flipY) stepY = -stepY;

            for (var y = 0; y < height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sy = Math.Max(0, (y + 0.5) * orientedHeight / height - 0.5);
                var y0 = (int)sy;
                var y1 = Math.Min(y0 + 1, orientedHeight - 1);
                var row0 = origin + y0 * stepY;
                var row1 = origin + y1 * stepY;
                var fy = sy - y0;

                for (var x = 0; x < width; x++)
                {
                    var sx = Math.Max(0, (x + 0.5) * orientedWidth / width - 0.5);
                    var x0 = (int)sx;
                    var x1 = Math.Min(x0 + 1, orientedWidth - 1);
                    var fx = sx - x0;
                    var top = Composite(source[row0 + x0 * stepX]) * (float)(1 - fx) +
                        Composite(source[row0 + x1 * stepX]) * (float)fx;
                    var bottom = Composite(source[row1 + x0 * stepX]) * (float)(1 - fx) +
                        Composite(source[row1 + x1 * stepX]) * (float)fx;
                    var color = top * (float)(1 - fy) + bottom * (float)fy;
                    pixels[y * width + x] = new Color32(
                        (byte)Math.Round(color.x),
                        (byte)Math.Round(color.y),
                        (byte)Math.Round(color.z),
                        byte.MaxValue
                    );
                }
            }

            return (pixels, width, height);
        }

        /// <summary>Composites a straight-alpha pixel over white before resampling.</summary>
        private static Vector3 Composite(
            Color32 pixel
        )
        {
            var alpha = pixel.a / 255f;
            var white = 255 - pixel.a;
            return new Vector3(
                white + pixel.r * alpha,
                white + pixel.g * alpha,
                white + pixel.b * alpha
            );
        }

        /// <summary>Reads orientation from a JPEG APP1 EXIF segment and defaults to upright.</summary>
        private static int ReadJpegOrientation(
            byte[] data
        )
        {
            var offset = 2;
            while (offset <= data.Length - 4 && data[offset++] == 0xff)
            {
                while (offset < data.Length && data[offset] == 0xff) offset++;
                if (offset > data.Length - 3) break;

                var marker = data[offset++];
                if (marker is 0xda or 0xd9) break;
                if (marker == 1 || (marker >= 0xd0 && marker <= 0xd8)) continue;

                var length = (data[offset] << 8) | data[offset + 1];
                if (length < 2 || length > data.Length - offset) break;
                var end = offset + length;
                var exif = offset + 2;
                if (marker == 0xe1 && length >= 16 &&
                    data[exif] == 'E' && data[exif + 1] == 'x' && data[exif + 2] == 'i' &&
                    data[exif + 3] == 'f' && data[exif + 4] == 0 && data[exif + 5] == 0)
                    return ReadTiffOrientation(
                        data,
                        exif + 6,
                        end
                    );

                offset = end;
            }

            return 1;
        }

        /// <summary>Reads the orientation entry from a bounded TIFF image directory.</summary>
        private static int ReadTiffOrientation(
            byte[] data,
            int start,
            int end
        )
        {
            var little = data[start] == 'I' && data[start + 1] == 'I';
            if (!little && (data[start] != 'M' || data[start + 1] != 'M')) return 1;
            if (ReadNumber(data, start + 2, 2, little) != 42) return 1;

            var offset = ReadNumber(data, start + 4, 4, little);
            if (offset > end - start - 2) return 1;
            var first = start + (int)offset;
            var count = Math.Min(ReadNumber(data, first, 2, little), (uint)((end - first - 2) / 12));
            for (var index = 0; index < count; index++)
            {
                var entry = first + 2 + index * 12;
                if (ReadNumber(data, entry, 2, little) != 0x0112 ||
                    ReadNumber(data, entry + 2, 2, little) != 3 ||
                    ReadNumber(data, entry + 4, 4, little) != 1)
                    continue;

                var orientation = ReadNumber(data, entry + 8, 2, little);
                return orientation >= 1 && orientation <= 8 ? (int)orientation : 1;
            }

            return 1;
        }

        /// <summary>Reads a validated unsigned TIFF integer in the declared byte order.</summary>
        private static uint ReadNumber(
            byte[] data,
            int offset,
            int length,
            bool little
        )
        {
            uint result = 0;
            for (var index = 0; index < length; index++)
                result = (result << 8) | data[offset + (little ? length - index - 1 : index)];
            return result;
        }
    }
}
