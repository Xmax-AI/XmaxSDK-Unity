//
//  IXmaxStorageManager.cs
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

namespace Xmax.SDK
{

    /// <summary>Uploads and downloads media using the client's storage service environment.</summary>
    ///
    /// <remarks>
    /// Create and call this manager on the Unity main thread. Byte arrays and upload files must remain
    /// unchanged until completion. File uploads infer MIME type when omitted; byte uploads require it.
    /// Progress describes the transfer only; safety-checked uploads complete after the additional check.
    /// Cancellation aborts transfer and removes partial downloads without replacing an existing destination.
    /// </remarks>
    public interface IXmaxStorageManager
    {

        /// <summary>Uploads encoded image bytes and optionally checks their content after transfer.</summary>
        ///
        /// <remarks>
        /// Compression defaults to JPEG quality 90 with a white background and a 1080 × 1920 pixel area
        /// limit. Compression uses Unity's PNG and JPEG decoders. Set compression to false to preserve the
        /// original bytes. The SDK detects their MIME type.
        /// </remarks>
        /// <param name="data">The encoded image bytes to upload.</param>
        /// <param name="safetyCheck">Whether to check the uploaded image and return the checked URL.</param>
        /// <param name="compression">Whether to resize as needed and encode as JPEG.</param>
        /// <param name="progress">The transfer progress callback, if supplied.</param>
        /// <param name="cancellationToken">Cancels the upload and any pending safety check.</param>
        Task<XmaxUploadedFile> UploadImageAsync(
            byte[] data,
            bool safetyCheck = false,
            bool compression = true,
            XmaxStorageProgressHandler progress = null,
            CancellationToken cancellationToken = default
        );

        /// <summary>Uploads a local image with optional JPEG compression and safety checking.</summary>
        Task<XmaxUploadedFile> UploadImageAsync(
            string filePath,
            bool safetyCheck = false,
            bool compression = true,
            XmaxStorageProgressHandler progress = null,
            CancellationToken cancellationToken = default
        );

        /// <summary>Uploads encoded video bytes after detecting the container MIME type.</summary>
        Task<XmaxUploadedFile> UploadVideoAsync(
            byte[] data,
            XmaxStorageProgressHandler progress = null,
            CancellationToken cancellationToken = default
        );

        /// <summary>Uploads a local video after detecting the container MIME type.</summary>
        Task<XmaxUploadedFile> UploadVideoAsync(
            string filePath,
            XmaxStorageProgressHandler progress = null,
            CancellationToken cancellationToken = default
        );

        /// <summary>Downloads image data and atomically commits the destination file.</summary>
        Task<XmaxDownloadedFile> DownloadImageAsync(
            Uri remoteUrl,
            string destinationPath,
            XmaxStorageProgressHandler progress = null,
            CancellationToken cancellationToken = default
        );

        /// <summary>Downloads video data and atomically commits the destination file.</summary>
        Task<XmaxDownloadedFile> DownloadVideoAsync(
            Uri remoteUrl,
            string destinationPath,
            XmaxStorageProgressHandler progress = null,
            CancellationToken cancellationToken = default
        );
    }
}
