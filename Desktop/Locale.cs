using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using System.Xml;

internal static class Locale
{
    internal static bool English;
    internal static readonly string Local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JosqueDPI");
    static readonly Dictionary<string, string> Translations = ReadTranslations();

    internal static byte[] Resource(string name)
    {
        using (var stream = typeof(Locale).Assembly.GetManifestResourceStream(name))
        {
            if (stream == null) throw new FileNotFoundException(name);
            using (var output = new MemoryStream()) { stream.CopyTo(output); return output.ToArray(); }
        }
    }

    static Dictionary<string, string> ReadTranslations()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var reader = new StringReader(Encoding.UTF8.GetString(Resource("English.tsv")).TrimStart('\uFEFF')))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                var pair = line.Split('\t');
                if (pair.Length != 2 || pair[1].Length == 0) throw new FormatException("English.tsv");
                result.Add(pair[0], pair[1]);
            }
        }
        return result;
    }

    internal static string Pick(string tr, string en) { return English ? en : tr; }
    internal static string T(string value)
    {
        const string conflict = "Adres başka bir profilde bulunuyor: ";
        if (English && value != null && value.StartsWith(conflict, StringComparison.Ordinal))
            return "Address already used by another profile: " + value.Substring(conflict.Length);
        if (English && value == "{Binding Name,StringFormat={}{0} düzenle}") return "{Binding Name,StringFormat=Edit {0}}";
        string result;
        return English && value != null && Translations.TryGetValue(value, out result) ? result : value;
    }

    internal static void Initialize()
    {
        try
        {
            string path = Path.Combine(Local, "language.txt");
            English = File.Exists(path) ? File.ReadAllText(path) == "en" :
                !File.Exists(Path.Combine(WindowsHost.Data, "settings.json")) &&
                System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void Choose(bool en)
    {
        Directory.CreateDirectory(Local);
        File.WriteAllText(Path.Combine(Local, "language.txt"), en ? "en" : "tr");
        English = en;
    }

    internal static Window Window()
    {
        using (var stream = typeof(Locale).Assembly.GetManifestResourceStream("Dashboard.xaml"))
        {
            if (!English) return (Window)XamlReader.Load(stream);
            var markup = new XmlDocument { XmlResolver = null };
            markup.Load(stream);
            foreach (XmlNode node in markup.SelectNodes("//text() | //@Content | //@Text | //@Title | //@ToolTip | //@Header | //@AutomationProperties.Name"))
                node.Value = T(node.Value);
            using (var reader = new XmlNodeReader(markup)) return (Window)XamlReader.Load(reader);
        }
    }
}
