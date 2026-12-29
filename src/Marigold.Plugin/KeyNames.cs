using System;
using System.IO;

namespace Marigold
{
    internal static class KeyNames
    {
        public static bool TrySave(string path, string[] current, string[] next, out string error)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(temp, next);
                if (File.Exists(path))
                    File.Replace(temp, path, path + ".bak");
                else
                    File.Move(temp, path);
                Array.Copy(next, current, next.Length);
                error = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                error = e.Message;
                return false;
            }
            finally
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
            }
        }

        // Physical US key legends. Keep the extra ISO key distinct from OemPipe.
        private static readonly string[] Symbols =
            { "'", ";", ",", ".", "-", "=", "/", "`", "[", "]", "\\", "ISO \\" };
        private static readonly string[] Codes =
        {
            "OemQuotes", "OemSemicolon", "OemComma", "OemPeriod", "OemMinus", "OemPlus",
            "OemQuestion", "OemTilde", "OemOpenBrackets", "OemCloseBrackets", "OemPipe", "OemBackslash"
        };

        public static string Normalize(string value)
        {
            value = (value ?? "").Trim();
            if (value.EndsWith("+", StringComparison.Ordinal))
                return value.Substring(0, value.Length - 1) + "OemPlus";
            int start = value.LastIndexOf('+') + 1;
            string key = value.Substring(start).Trim();
            if (key.Length == 1 && key[0] >= '0' && key[0] <= '9')
                return value.Substring(0, start) + "D" + key;
            if (key.Length == 1 || key.Equals("ISO \\", StringComparison.OrdinalIgnoreCase))
            {
                int index = key.Length == 1 ? Array.IndexOf(Symbols, key) : Symbols.Length - 1;
                if (index >= 0) return value.Substring(0, start) + Codes[index];
            }
            if (key.Equals("apostrophe", StringComparison.OrdinalIgnoreCase))
                return value.Substring(0, start) + "OemQuotes";
            return value;
        }

        public static string Display(string value)
        {
            value = Normalize(value);
            int start = value.LastIndexOf('+') + 1;
            string key = value.Substring(start).Trim();
            if (key.Length == 2 && (key[0] == 'D' || key[0] == 'd') && key[1] >= '0' && key[1] <= '9')
                return value.Substring(0, start) + key[1];
            for (int i = 0; i < Codes.Length; i++)
                if (key.Equals(Codes[i], StringComparison.OrdinalIgnoreCase))
                    return value.Substring(0, start) + Symbols[i];
            return value;
        }
    }
}
