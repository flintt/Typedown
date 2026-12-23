using Typedown.Core.Enums;
using Windows.Foundation;
using Microsoft.UI.Xaml;

namespace Typedown.Core.Models
{
    public class PdfPrintSettings
    {
        public PrintOrientation Orientation { get; set; }

        public double? ScaleFactor { get; set; }

        public Size? PageSize { get; set; }

        public Thickness? Margin { get; set; }

        public bool ShouldPrintHeaderAndFooter { get; set; }

        public string Header { get; set; } = string.Empty;

        public string Footer { get; set; } = string.Empty;

        /// <summary>The document exported: a picture on a network share is loaded only from the computer it is on.</summary>
        public string DocumentPath { get; set; }
    }
}
