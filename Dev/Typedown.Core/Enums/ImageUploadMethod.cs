using System;
using System.Collections.Generic;
using System.Linq;
using Typedown.Core.Utilities;

namespace Typedown.Core.Enums
{
    public enum ImageUploadMethod
    {
        [Locale("None")]
        None = 0,

        [Locale("ImageUpload.Methods.FTP")]
        FTP = 1,

        [Locale("ImageUpload.Methods.SCP")]
        Git = 2,

        [Locale("ImageUpload.Methods.OSS")]
        OSS = 3,

        [Locale("ImageUpload.Methods.SCP")]
        SCP = 4,

        /// <summary>A WebDAV connection saved in Settings > Cloud storage (2026-12-04).</summary>
        [Locale("ImageUpload.Methods.WebDav")]
        WebDav = 5,

        [Locale("ImageUpload.Methods.PowerShell")]
        PowerShell = 1024
    }

    public static partial class Enumerable
    {
        public static IReadOnlyList<ImageUploadMethod> ImageUploadMethods { get; } = Enum.GetValues(typeof(ImageUploadMethod)).Cast<ImageUploadMethod>().ToList();

        public static IReadOnlyList<ImageUploadMethod> AvailableImageUploadMethods { get; } = new List<ImageUploadMethod>() { ImageUploadMethod.OSS, ImageUploadMethod.WebDav, ImageUploadMethod.PowerShell };
    }
}
