//
//  StorageUploadContentType.cs
//  XmaxSDK
//
//  Author: 翁跃庭 (Yueting Weng)
//  GitHub: https://github.com/XingMai/XmaxSDK-Unity
//
//  Copyright (c) 2026 XMAX.AI PTE. LTD.
//

using System;
using System.IO;
using System.Text;

namespace Xmax.SDK
{
    /// <summary>Identifies supported upload formats from a bounded file prefix.</summary>
    internal static class StorageUploadContentType
    {

        /// <summary>The maximum number of bytes used to identify a format.</summary>
        private const int HeaderLimit = 4096;

        /// <summary>The byte-preserving encoding used to compare binary and ASCII signatures.</summary>
        private static readonly Encoding HeaderEncoding = Encoding.GetEncoding(28591);

        /// <summary>Detects a MIME type for the requested media category without decoding the media.</summary>
        internal static string Detect(
            StorageUploadSource source,
            StorageMediaType mediaType
        )
        {
            string header;
            if (source.Data != null)
                header = HeaderEncoding.GetString(
                    source.Data,
                    0,
                    Math.Min(source.Data.Length, HeaderLimit)
                );
            else
            {
                using var stream = File.OpenRead(source.FilePath);
                using var reader = new BinaryReader(stream);
                header = HeaderEncoding.GetString(reader.ReadBytes(HeaderLimit));
            }

            var type = mediaType == StorageMediaType.Image ? DetectImage(header) : DetectVideo(header);
            return type ?? throw new XmaxException(
                XmaxErrorCode.MediaError,
                mediaType == StorageMediaType.Image ? "Unrecognized image format." : "Unrecognized video container."
            );
        }

        /// <summary>Matches raster and SVG image signatures.</summary>
        private static string DetectImage(
            string header
        )
        {
            if (Matches(header, 0, "\u00ff\u00d8\u00ff")) return "image/jpeg";
            if (Matches(header, 0, "\u0089PNG\r\n\u001a\n")) return "image/png";
            if (Matches(header, 0, "GIF87a") || Matches(header, 0, "GIF89a")) return "image/gif";
            if (header.Length >= 26 && Matches(header, 0, "BM")) return "image/bmp";
            if (Matches(header, 0, "II*\0") || Matches(header, 0, "MM\0*")) return "image/tiff";
            if (header.Length >= 16 && Matches(header, 0, "RIFF") && Matches(header, 8, "WEBP")) return "image/webp";
            if (header.Length >= 16 && Matches(header, 4, "ftyp"))
                return DetectBrands(
                    header,
                    0,
                    BoxSize(header, 0),
                    StorageMediaType.Image
                );
            return IsSvg(header) ? "image/svg+xml" : null;
        }

        /// <summary>Matches EBML, AVI, MPEG transport streams, and ISO media containers.</summary>
        private static string DetectVideo(
            string header
        )
        {
            if (Matches(header, 0, "\u001aE\u00df\u00a3")) return DetectEbmlVideo(header);
            if (Matches(header, 0, "RIFF") && Matches(header, 8, "AVI ")) return "video/x-msvideo";
            if (IsTransportStream(header, 188, 0) || IsTransportStream(header, 192, 4) || IsTransportStream(header, 204, 0))
                return "video/mp2t";

            for (var offset = 0; offset + 8 <= header.Length;)
            {
                var size = BoxSize(
                    header,
                    offset
                );
                if (size < 8) return null;
                switch (header.Substring(offset + 4, 4))
                {
                    case "ftyp":
                        return DetectBrands(
                            header,
                            offset,
                            size,
                            StorageMediaType.Video
                        );
                    case "moov":
                        return size >= 16 && offset + 16 <= header.Length ? "video/quicktime" : null;
                    case "wide":
                        return size == 8 && Matches(header, offset + 12, "mdat") ? "video/quicktime" : null;
                    case "free":
                    case "skip":
                        break;
                    default:
                        return null;
                }

                if (size > header.Length - offset) return null;
                offset += (int)size;
            }

            return null;
        }

        /// <summary>Identifies the declared media from ISO major and compatible brands.</summary>
        private static string DetectBrands(
            string header,
            int offset,
            long boxSize,
            StorageMediaType mediaType
        )
        {
            if (boxSize < 16 || boxSize % 4 != 0 || offset + 16 > header.Length) return null;

            var end = (int)Math.Min(offset + boxSize, header.Length);
            var majorBrand = header.Substring(offset + 8, 4);
            if (mediaType == StorageMediaType.Video && (majorBrand == "M4A " || majorBrand == "M4B " || majorBrand == "M4P "))
                return null;

            string type = null;
            for (var position = offset + 8; position + 4 <= end; position += 4)
            {
                if (position == offset + 12) continue;
                var brand = header.Substring(position, 4);
                var imageType = ImageBrandType(brand);
                if (mediaType == StorageMediaType.Video)
                {
                    if (imageType != null) return null;
                    type ??= VideoBrandType(brand);
                }
                else
                {
                    if (imageType == "image/avif") return imageType;
                    if (imageType == "image/heic" || type == null) type = imageType;
                }
            }

            return type;
        }

        /// <summary>Maps ISO image brands to their MIME types.</summary>
        private static string ImageBrandType(
            string brand
        ) => brand switch
        {
            "avif" or "avis" => "image/avif",
            "heic" or "heix" or "hevc" or "hevx" => "image/heic",
            "mif1" or "msf1" => "image/heif",
            _ => null
        };

        /// <summary>Maps ISO video brands to their MIME types.</summary>
        private static string VideoBrandType(
            string brand
        ) => brand switch
        {
            "qt  " => "video/quicktime",
            "M4V " or "M4VH" or "M4VP" => "video/x-m4v",
            "isom" or "iso2" or "iso3" or "iso4" or "iso5" or "iso6" or "iso7" or "iso8" or "iso9"
                or "mp41" or "mp42" or "avc1" or "hvc1" or "hev1" or "dash" or "msnv" or "MSNV"
                or "cmfc" or "cmfs" => "video/mp4",
            _ when brand.StartsWith("3g2", StringComparison.Ordinal) => "video/3gpp2",
            _ when brand[0] == '3' && brand[1] == 'g' && "prseg".IndexOf(brand[2]) >= 0 => "video/3gpp",
            _ => null
        };

        /// <summary>Reads the DocType element of an EBML header.</summary>
        private static string DetectEbmlVideo(
            string header
        )
        {
            var offset = 4;
            if (!ReadEbmlField(header, header.Length, ref offset, true, out var length)) return null;

            var end = (int)Math.Min(offset + length, header.Length);
            while (offset < end)
            {
                if (!ReadEbmlField(header, end, ref offset, false, out var id) ||
                    !ReadEbmlField(header, end, ref offset, true, out var size) || size > end - offset)
                    return null;

                if (id == 0x4282)
                    return header.Substring(offset, (int)size) switch
                    {
                        "webm" => "video/webm",
                        "matroska" => "video/x-matroska",
                        _ => null
                    };

                offset += (int)size;
            }

            return null;
        }

        /// <summary>Reads a bounded EBML ID or size and advances to the next field.</summary>
        private static bool ReadEbmlField(
            string header,
            int end,
            ref int offset,
            bool size,
            out long value
        )
        {
            value = 0;
            if (offset >= end || header[offset] == 0) return false;
            var mask = 128;
            var length = 1;
            var first = header[offset];
            while ((first & mask) == 0)
            {
                mask >>= 1;
                length++;
            }

            if (length > end - offset || (!size && length > 4)) return false;
            value = size ? first & (mask - 1) : first;
            for (var index = 1; index < length; index++)
                value = (value << 8) | header[offset + index];
            offset += length;
            return true;
        }

        /// <summary>Checks three consecutive MPEG transport stream headers.</summary>
        private static bool IsTransportStream(
            string header,
            int packetSize,
            int offset
        )
        {
            for (var index = 0; index < 3; index++, offset += packetSize)
                if (offset + 3 >= header.Length || header[offset] != 'G' || (header[offset + 3] & 0x30) == 0)
                    return false;
            return true;
        }

        /// <summary>Finds an SVG root after an optional UTF-8 BOM, XML prolog, or comments.</summary>
        private static bool IsSvg(
            string header
        )
        {
            var offset = Matches(header, 0, "\u00ef\u00bb\u00bf") ? 3 : 0;
            while (offset < header.Length)
            {
                while (offset < header.Length && " \t\r\n".IndexOf(header[offset]) >= 0) offset++;
                if (offset + 4 < header.Length && Matches(header, offset, "<svg") &&
                    " \t\r\n/>".IndexOf(header[offset + 4]) >= 0)
                    return true;

                var closing = Matches(header, offset, "<?xml") ? "?>" :
                    Matches(header, offset, "<!--") ? "-->" :
                    Matches(header, offset, "<!DOCTYPE svg") ? ">" : null;
                if (closing == null) return false;
                var end = header.IndexOf(closing, offset, StringComparison.Ordinal);
                if (end < 0) return false;
                offset = end + closing.Length;
            }

            return false;
        }

        /// <summary>Reads a four-byte ISO box length from a validated header.</summary>
        private static long BoxSize(
            string header,
            int offset
        ) => ((long)header[offset] << 24) | ((long)header[offset + 1] << 16) |
            ((long)header[offset + 2] << 8) | header[offset + 3];

        /// <summary>Checks whether a signature appears at the specified offset.</summary>
        private static bool Matches(
            string header,
            int offset,
            string signature
        ) => signature.Length <= header.Length - offset &&
            string.CompareOrdinal(header, offset, signature, 0, signature.Length) == 0;
    }
}
