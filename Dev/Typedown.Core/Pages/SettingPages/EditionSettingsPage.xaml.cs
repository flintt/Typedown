using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Typedown.Core.Utilities;

namespace Typedown.Core.Pages.SettingPages
{
    /// <summary>
    /// An edition's own category in the settings (EditionHooks.AddSettingsCategory): the page is the same for each, its
    /// name the navigation's parameter, its content what the category builds. Typedown has none.
    /// </summary>
    public sealed partial class EditionSettingsPage : Page
    {
        public EditionSettingsPage()
        {
            InitializeComponent();
        }

        /// <summary>The category shown (its route name), or null before one is.</summary>
        public string Category { get; private set; }

        /// <summary>The category's title in the interface's language (the breadcrumb's).</summary>
        public string Title
        {
            get
            {
                try { return EditionHooks.FindSettingsCategory(Category)?.Title?.Invoke() ?? ""; }
                catch (System.Exception ex) { Log.WriteLocal("EditionSettingsTitle", ex.ToString()); return ""; }
            }
        }

        /// <summary>Shows the category of that name (a route's "Name?query" taken as Name); the same one again is left as it is.</summary>
        public void Show(string name)
        {
            name = name?.Split('?')[0];
            if (string.IsNullOrEmpty(name) || name == Category) return;
            Category = name;
            try
            {
                CategoryPresenter.Content = EditionHooks.FindSettingsCategory(name)?.Build?.Invoke();
            }
            catch (System.Exception ex)
            {
                Log.WriteLocal("EditionSettingsPage", ex.ToString());
            }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Show(e.Parameter as string);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            // What it built unhooks itself as it leaves the tree (its Unloaded); nothing of it is kept.
            CategoryPresenter.Content = null;
            Category = null;
        }
    }
}
