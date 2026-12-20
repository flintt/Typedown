using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using System;
using System.ComponentModel;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Typedown.Core.Controls.FloatControls;
using Typedown.Core.Interfaces;
using Typedown.Core.Models;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Windows.Foundation;

namespace Typedown.Core.ViewModels
{
    public sealed partial class FloatViewModel : INotifyPropertyChanged, IDisposable
    {
        public IServiceProvider ServiceProvider { get; }

        public enum FindReplaceDialogState { None, Search, Replace }

        public FindReplaceDialogState FindReplaceDialogOpen { get; set; }

        public Command<FindReplaceDialogState> SearchCommand { get; } = new();

        /// <summary>
        /// Edit > Find and replace > Replace / Replace all, and their shortcuts: what the find bar's two buttons do. The bar
        /// not open for replacing, it opens so (the words to replace with are typed there first).
        /// </summary>
        public Command<System.Reactive.Unit> ReplaceOneCommand { get; } = new();

        public Command<System.Reactive.Unit> ReplaceAllCommand { get; } = new();

        /// <summary>A replace asked for by command: true for the one match, false for all (the find bar answers it).</summary>
        public event Action<bool> ReplaceRequested;

        public AppViewModel ViewModel => ServiceProvider.GetService<AppViewModel>();

        public EventCenter EventCenter => ServiceProvider.GetService<EventCenter>();

        public IMarkdownEditor MarkdownEditor => ServiceProvider.GetService<IMarkdownEditor>();

        private readonly CompositeDisposable disposables = new();

        public FloatViewModel(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider;
            Subscribe("OpenFrontMenu", OnOpenFrontMenu);
            // A message from the page must never be able to end the process: each of these draws something, and
            // a failure to draw is worth a line in the log, not a crash.
            Subscribe("OpenFormatPicker", OnOpenFormatPicker);
            Subscribe("OpenImageSelector", OnOpenImageSelector);
            Subscribe("OpenTableTools", OnOpenTableTools);
            Subscribe("OpenImageToolbar", OnOpenImageToolbar);
            Subscribe("OpenToolTip", OnOpenToolTip);
            this.WhenPropertyChanged(nameof(FindReplaceDialogOpen)).Subscribe(_ => OnFindReplaceDialogOpenChange(FindReplaceDialogOpen));
            SearchCommand.OnExecute.Subscribe(Search);
            ReplaceOneCommand.OnExecute.Subscribe(_ => Replace(true));
            ReplaceAllCommand.OnExecute.Subscribe(_ => Replace(false));
        }

        private void Subscribe(string name, Action<JToken> handler)
        {
            EventCenter.GetObservable<EditorEventArgs>(name).Subscribe(x =>
            {
                try
                {
                    handler(x.Args);
                }
                catch (Exception ex)
                {
                    Log.Debug($"{name}: {ex.GetType().Name}: {ex.Message}");
                }
            });
        }

        /// <summary>Raised every time the search shortcut is pressed, so the bar can take focus even when it
        /// was already open — pressing it again after clicking back into the document used to do nothing.</summary>
        public event Action FocusSearchRequested;

        public void Search(FindReplaceDialogState open)
        {
            FindReplaceDialogOpen = open;
            var text = ViewModel.EditorViewModel.SelectionText;
            ViewModel.EditorViewModel.SearchValue = text;
            if (!string.IsNullOrEmpty(text))
                ViewModel.EditorViewModel.OnSearch();
            FocusSearchRequested?.Invoke();
        }

        private void Replace(bool single)
        {
            if (FindReplaceDialogOpen != FindReplaceDialogState.Replace)
            {
                Search(FindReplaceDialogState.Replace);
                return;
            }
            ReplaceRequested?.Invoke(single);
        }

        public void OnFindReplaceDialogOpenChange(FindReplaceDialogState open)
        {
            MarkdownEditor?.PostMessage("SearchOpenChange", new { open = (int)open });
            // The results list is the bar's search: it closes with the bar, the side pane back as it was.
            if (open == FindReplaceDialogState.None)
                ServiceProvider.GetService<UIViewModel>()?.CloseFindResults();
        }

        public void OnOpenImageToolbar(JToken args)
        {
            var imageToolbar = ServiceProvider.GetService<ImageToolbar>();
            var rect = args["boundingClientRect"].ToObject<Rect>();
            var attrs = args["attrs"];
            imageToolbar.Open(rect, attrs);
        }

        public void OnOpenFrontMenu(JToken args)
        {
            var frontMenu = ServiceProvider.GetService<FrontMenu>();
            var rect = args["boundingClientRect"].ToObject<Rect>();
            frontMenu.Open(rect);
        }

        /// <summary>
        /// The editor asks for the little formatting toolbar when a selection is made — double-clicking a word
        /// is enough. This edition has never drawn one, and the stub that stood here threw, which took the
        /// whole process down. Until there is one, the request is noted and ignored.
        /// </summary>
        public void OnOpenFormatPicker(JToken args)
        {
            Log.Debug("OpenFormatPicker: no formatting toolbar in this edition; ignoring");
        }

        public void OnOpenImageSelector(JToken args)
        {
            var selector = ServiceProvider.GetService<ImageSelector>();
            var rect = args["boundingClientRect"].ToObject<Rect>();
            var info = args["imageInfo"];
            selector.Open(rect, info);
        }

        public void OnOpenTableTools(JToken args)
        {
            var tableTools = ServiceProvider.GetService<TableTools>();
            var rect = args["boundingClientRect"].ToObject<Rect>();
            var type = args["tableInfo"]["barType"].ToString();
            tableTools.Open(rect, type);
        }

        private ToolTip openedToolTip;

        public void OnOpenToolTip(JToken args)
        {
            openedToolTip?.Hide();
            openedToolTip = null;
            if (args["open"].ToObject<bool>())
            {
                openedToolTip = ServiceProvider.GetService<ToolTip>();
                var name = args["tooltip"].ToString();
                var text = Locale.GetString(name) ?? name;
                // A link's tooltip says where it goes too (its address, shortened by the page if long): the address is
                // hidden while the caret is in the link's text (the user, 2026-12-21).
                var detail = args["detail"]?.ToString();
                if (!string.IsNullOrEmpty(detail)) text += "\n" + detail;
                openedToolTip.Open(text);
            }
        }

        public void Dispose()
        {
            disposables.Dispose();
        }
    }
}
