using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Typedown.Core.Interfaces;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;

namespace Typedown.Services
{
    internal class FileOperation : IFileOperation
    {
        private readonly IServiceProvider serviceProvider;

        public FileOperation(IServiceProvider serviceProvider) => this.serviceProvider = serviceProvider;

        // The window Windows' questions (a file of the same name, deleting for good) belong to: they open in front of it.
        // None, they could open behind it, the window waiting on one it did not show (B11).
        private IntPtr Owner => serviceProvider.GetService<AppViewModel>()?.MainWindow ?? IntPtr.Zero;

        private bool Run(PInvoke.FileFuncFlags func, IEnumerable<string> from, string to, IntPtr owner)
        {
            var shf = new PInvoke.SHFILEOPSTRUCT
            {
                hwnd = owner,
                wFunc = func,
                fFlags = PInvoke.FILEOP_FLAGS.FOF_ALLOWUNDO,
                pFrom = ShellFileJob.PathList(from),
                pTo = to == null ? null : to + "\0",
            };
            var result = PInvoke.SHFileOperation(ref shf);
            Log.Debug($"file operation: {func} of {from.Count()} item(s){(to == null ? "" : " to " + to)}: 0x{result:X}");
            return result == 0;
        }

        // Off the window's thread (its questions still the window's): a move of a large folder, or a question open, does
        // not hold the window.
        private Task<bool> RunAsync(PInvoke.FileFuncFlags func, StringCollection from, string to)
        {
            var owner = Owner;
            var paths = from.Cast<string>().ToList();
            return ShellFileJob.RunAsync(() => Run(func, paths, to, owner));
        }

        public Task<bool> DeleteAsync(StringCollection files) => RunAsync(PInvoke.FileFuncFlags.FO_DELETE, files, null);

        public Task<bool> CopyAsync(StringCollection files, string to) => RunAsync(PInvoke.FileFuncFlags.FO_COPY, files, to);

        public Task<bool> MoveAsync(StringCollection files, string to) => RunAsync(PInvoke.FileFuncFlags.FO_MOVE, files, to);

        // A rename stays on the window's thread (its callers want the answer at once; it is quick), its question the window's.
        public bool Rename(string from, string to) => Run(PInvoke.FileFuncFlags.FO_RENAME, new[] { from }, to, Owner);

        public async Task CutToClipboardAsync(StringCollection files)
        {
            var dataPackage = new global::Windows.ApplicationModel.DataTransfer.DataPackage();
            var storageItems = new List<global::Windows.Storage.IStorageItem>();

            foreach (string filePath in files)
            {
                var file = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(filePath);
                storageItems.Add(file);
            }

            dataPackage.SetStorageItems(storageItems);
            dataPackage.RequestedOperation = global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
            global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dataPackage);
        }

        public async Task CopyToClipboardAsync(StringCollection files)
        {
            var dataPackage = new global::Windows.ApplicationModel.DataTransfer.DataPackage();
            var storageItems = new List<global::Windows.Storage.IStorageItem>();

            foreach (string filePath in files)
            {
                var file = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(filePath);
                storageItems.Add(file);
            }

            dataPackage.SetStorageItems(storageItems);
            dataPackage.RequestedOperation = global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
            global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dataPackage);
        }

        public bool IsPasteEnabled
        {
            get
            {
                // Another program holding the clipboard: nothing to paste now, rather than an exception for the menu.
                try
                {
                    var view = global::Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
                    return view.Contains(global::Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems);
                }
                catch (Exception ex)
                {
                    Log.Debug($"folder paste: the clipboard could not be read: {ex.Message}");
                    return false;
                }
            }
        }

        public async System.Threading.Tasks.Task PasteFromClipboardAsync(string to)
        {
            if (IsPasteEnabled)
            {
                var view = global::Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
                // Awaited: GetResults on the read not finished yet threw ("a method was called at an unexpected time").
                var storageItems = await view.GetStorageItemsAsync();
                var files = new StringCollection();

                foreach (var item in storageItems)
                {
                    files.Add(item.Path);
                }

                if (view.RequestedOperation.HasFlag(global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move))
                {
                    await MoveAsync(files, to);
                }
                else
                {
                    await CopyAsync(files, to);
                }
            }
        }

        public bool IsFilenameValid(string sourceFolder, string fileName)
        {
            var path = Path.Combine(sourceFolder, fileName);
            return !string.IsNullOrEmpty(fileName) &&
                fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                !File.Exists(path) && !Directory.Exists(path);
        }
    }
}