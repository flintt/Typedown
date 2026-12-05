using Microsoft.Extensions.DependencyInjection;
using Typedown.Controls;
using Typedown.Core.Controls.FloatControls;
using Typedown.Core.Interfaces;
using Typedown.Core.Services;
using Typedown.Core.ViewModels;
using Typedown.Services;

namespace Typedown
{
    public static class Injection
    {
        public static ServiceProvider ServiceProvider { get; }

        static Injection()
        {
            if (ServiceProvider == null)
            {
                var builder = new ServiceCollection();
                RegisterViewModel(builder);
                RegisterService(builder);
                RegisterComponent(builder);
                Edition.Register(builder); // nothing in Typedown (Edition.cs)
                ServiceProvider = builder.BuildServiceProvider();
                Edition.Start(ServiceProvider);
#if !NO_SEND_TO_PHONE
                // Send to phone's entries (Settings > Export > Send to phone, asked once before the relay is used), after
                // the edition's own.
                Mobile.PhoneReading.Register();
#endif
                // Secrets earlier versions kept in Windows' credential locker, moved to the app's own file in the background
                // a little after the start: a locker that does not answer holds nothing up (2026-12-04, hp).
                _ = System.Threading.Tasks.Task.Run(async () =>
                {
                    await System.Threading.Tasks.Task.Delay(System.TimeSpan.FromSeconds(5));
                    try { await Core.Services.StorageConnectionStore.MoveFromLockerAsync(); }
                    catch (System.Exception ex) { Core.Utilities.Log.WriteLocal("CloudStorage", "moving secrets from the credential locker: " + ex.Message); }
#if !NO_SEND_TO_PHONE
                    Mobile.PhoneReading.MoveSecretsFromLocker();
                    // Own storage's clean-up a minute after the start, then every 30 minutes while objects wait.
                    Mobile.PhoneReading.StartCleanupLoop();
#endif
                });
            }
        }

        private static void RegisterViewModel(ServiceCollection builder)
        {
            builder.AddScoped<AppViewModel>();
            builder.AddScoped<EditorViewModel>();
            builder.AddScoped<FileViewModel>();
            builder.AddScoped<FloatViewModel>();
            builder.AddScoped<FormatViewModel>();
            builder.AddScoped<ParagraphViewModel>();
            builder.AddScoped<SettingsViewModel>();
            builder.AddScoped<UIViewModel>();
            builder.AddScoped<TabsViewModel>();
            builder.AddScoped<HomeViewModel>();
        }

        private static void RegisterService(ServiceCollection builder)
        {
            builder.AddScoped<IClipboard, Clipboard>();
            builder.AddScoped<IFileConverter, FileConverter>();
            builder.AddScoped<IFileExport, FileExport>();
            builder.AddScoped<IFileOperation, FileOperation>();
            builder.AddScoped<IKeyboardAccelerator, KeyboardAccelerator>();
            builder.AddScoped<IPowerShellService, PowerShellService>();
            builder.AddScoped<IWindowService, WindowService>();
            builder.AddScoped<AutoBackup>();
            builder.AddScoped<EventCenter>();
            builder.AddScoped<ImageAction>();
            builder.AddScoped<ImageUpload>();
            builder.AddScoped<RemoteInvoke>();
            builder.AddScoped<Transport>();
            builder.AddSingleton<AccessHistory>();
        }

        private static void RegisterComponent(ServiceCollection builder)
        {
            builder.AddScoped<IMarkdownEditor, MarkdownEditor>();
            builder.AddTransient<FrontMenu>();
            builder.AddTransient<TableTools>();
            builder.AddTransient<ImageSelector>();
            builder.AddTransient<ImageToolbar>();
            builder.AddTransient<ToolTip>();
        }
    }
}
