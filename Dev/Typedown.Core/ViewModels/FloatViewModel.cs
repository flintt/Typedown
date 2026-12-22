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

        /// <summary>
        /// The find bar's "In selection only" (the user, 2026-12-22: edit several places, the range kept in hand): the
        /// matches counted, stepped through and replaced are those inside the range the page took when it came on - the
        /// selection then, drawn with a faint background. On by itself when the bar opens on a selection of more than
        /// one line or of <see cref="LongSelection"/> characters or more (as VS Code's), off when the bar closes. The page
        /// says whether it holds a range (SearchScopeState): with nothing selected it does not come on.
        /// </summary>
        public bool SearchInSelection { get; set; }

        /// <summary>A selection at least this long opens the find bar with "In selection only" on.</summary>
        public const int LongSelection = 80;

        /// <summary>Whether a selection of this text opens the find bar with "In selection only" on.</summary>
        public static bool OpensInSelection(string text) =>
            !string.IsNullOrEmpty(text) && (text.TrimEnd('\n', '\r').Contains('\n') || text.Length >= LongSelection);

        // Set while the host itself changes SearchInSelection (the bar opened or closed, the page's word): no message for it.
        private bool scopeFromHost;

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
            this.WhenPropertyChanged(nameof(SearchInSelection)).Subscribe(_ => OnSearchInSelectionChange());
            Subscribe("SearchScopeState", OnSearchScopeState);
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
            var editor = ViewModel.EditorViewModel;
            var text = editor.SelectionText;
            // A selection of several lines, or a long one, is the range to search in, not the words to search for: the
            // bar keeps the words it had. The page takes the selection as the range before the search moves it (fresh:
            // the selection now is the reader's, whatever the bar later selects).
            var scope = OpensInSelection(text);
            SetSearchInSelection(scope);
            MarkdownEditor?.PostMessage("SearchScope", new { on = scope, fresh = true });
            if (!scope)
            {
                editor.SearchValue = text;
                if (!string.IsNullOrEmpty(text))
                    editor.OnSearch();
            }
            else if (!string.IsNullOrEmpty(editor.SearchValue))
                editor.OnSearch();
            FocusSearchRequested?.Invoke();
        }

        private void SetSearchInSelection(bool on)
        {
            scopeFromHost = true;
            try
            {
                SearchInSelection = on;
            }
            finally
            {
                scopeFromHost = false;
            }
        }

        // The reader turned it on or off in the bar: the page takes the range (the selection, else the one the bar was
        // opened on) or lets it go, and searches again.
        private void OnSearchInSelectionChange()
        {
            if (scopeFromHost) return;
            MarkdownEditor?.PostMessage("SearchScope", new { on = SearchInSelection, fresh = false });
            if (!string.IsNullOrEmpty(ViewModel.EditorViewModel.SearchValue))
                ViewModel.EditorViewModel.OnSearch();
        }

        // The page's word: whether it holds a range (none to take, or the range gone with the text it was in).
        private void OnSearchScopeState(JToken args)
        {
            var on = args?["on"]?.Value<bool>() == true;
            if (on != SearchInSelection) Log.Debug($"find: in selection {(on ? "on" : "off")} (the page)");
            SetSearchInSelection(on);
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
            // The range goes with the bar (the page lets it go as the bar closes).
            if (open == FindReplaceDialogState.None)
                SetSearchInSelection(false);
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
