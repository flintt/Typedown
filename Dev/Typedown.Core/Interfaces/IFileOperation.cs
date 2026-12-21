using System.Collections.Specialized;
using System.Threading.Tasks;

namespace Typedown.Core.Interfaces
{
    public interface IFileOperation
    {
        // Off the window's thread, Windows' questions owned by the window (B11): await them.
        Task<bool> DeleteAsync(StringCollection files);

        Task<bool> CopyAsync(StringCollection files, string to);

        Task<bool> MoveAsync(StringCollection files, string to);

        bool Rename(string from, string to);

        Task CutToClipboardAsync(StringCollection files);

        Task CopyToClipboardAsync(StringCollection files);

        bool IsPasteEnabled { get; }

        System.Threading.Tasks.Task PasteFromClipboardAsync(string to);

        bool IsFilenameValid(string sourceFolder, string fileName);
    }
}
