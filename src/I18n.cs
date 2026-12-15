using System.Globalization;
using System.Resources;
using System.Threading;

namespace ResetAnyDesk
{
    internal static class I18n
    {
        // Keep both languages in the portable executable, including the elevated process.
        static readonly ResXResourceSet pt = Load("pt-BR");
        static readonly ResXResourceSet en = Load("en-GB");
        static ResXResourceSet current;

        static I18n()
        {
            English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "pt";
        }

        static ResXResourceSet Load(string language)
        {
            return new ResXResourceSet(typeof(I18n).Assembly.GetManifestResourceStream("Strings." + language + ".resx"));
        }

        internal static bool English
        {
            get { return current == en; }
            set
            {
                current = value ? en : pt;
                var culture = CultureInfo.GetCultureInfo(value ? "en-GB" : "pt-BR");
                CultureInfo.DefaultThreadCurrentUICulture = culture;
                Thread.CurrentThread.CurrentUICulture = culture;
            }
        }

        internal static string Get(string key)
        {
            return current.GetString(key);
        }
    }
}
