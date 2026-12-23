using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

namespace Typedown.Core.Models.ExportConfigModels
{
    public partial class ConfigModel : INotifyPropertyChanged
    {
        public Dictionary<string, JToken> Addition { get; } = new();

        public string ScriptAfter { get; } = string.Empty;

        /// <param name="documentPath">The document exported (null when not saved): what the export may read from a network share.</param>
        public virtual Task Export(IServiceProvider serviceProvider, string html, string filePath, string documentPath = null) => null;
    }
}
