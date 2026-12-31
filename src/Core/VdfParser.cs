using System;
using System.Collections.Generic;
using System.Text;

namespace WinFolderCleanerApp
{
    public class VdfNode
    {
        public string Name = "";
        public string Value; // null quando for objeto com filhos
        public List<VdfNode> Children = new List<VdfNode>();

        public bool IsObject { get { return Value == null; } }

        public VdfNode Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < Children.Count; i++)
                if (Children[i].Name.Equals(key, StringComparison.OrdinalIgnoreCase)) return Children[i];
            return null;
        }

        public string GetString(string key)
        {
            VdfNode n = Get(key);
            return n != null && n.Value != null ? n.Value : "";
        }
    }

    // Parser VDF/ACF (Valve KeyValues) puro em C# 5.
    // Estrutura inspirada no formato documentado pela Valve e pelo Bulk Crap Uninstaller (Apache 2.0).
    public static class VdfParser
    {
        public static VdfNode Parse(string text)
        {
            VdfNode root = new VdfNode { Name = "" };
            if (string.IsNullOrEmpty(text)) return root;
            int pos = 0;
            ParseObject(text, ref pos, root);
            return root;
        }

        static void SkipWhiteAndComments(string s, ref int pos)
        {
            int len = s.Length;
            while (pos < len)
            {
                char c = s[pos];
                if (char.IsWhiteSpace(c)) { pos++; continue; }
                if (c == '/' && pos + 1 < len && s[pos + 1] == '/')
                {
                    pos += 2;
                    while (pos < len && s[pos] != '\n') pos++;
                    continue;
                }
                break;
            }
        }

        static string ReadToken(string s, ref int pos)
        {
            SkipWhiteAndComments(s, ref pos);
            int len = s.Length;
            if (pos >= len) return null;

            if (s[pos] == '{' || s[pos] == '}')
            {
                string brace = s[pos].ToString();
                pos++;
                return brace;
            }

            if (s[pos] == '"')
            {
                pos++;
                StringBuilder sb = new StringBuilder();
                while (pos < len)
                {
                    char c = s[pos++];
                    if (c == '\\' && pos < len)
                    {
                        char next = s[pos++];
                        if (next == 'n') sb.Append('\n');
                        else if (next == 't') sb.Append('\t');
                        else if (next == 'r') sb.Append('\r');
                        else sb.Append(next);
                        continue;
                    }
                    if (c == '"') break;
                    sb.Append(c);
                }
                return sb.ToString();
            }

            int start = pos;
            while (pos < len && !char.IsWhiteSpace(s[pos]) && s[pos] != '{' && s[pos] != '}' && s[pos] != '"')
                pos++;
            return s.Substring(start, pos - start);
        }

        static void ParseObject(string s, ref int pos, VdfNode target)
        {
            while (pos < s.Length)
            {
                string key = ReadToken(s, ref pos);
                if (key == null || key == "}") return;
                if (key == "{") continue;

                string next = ReadToken(s, ref pos);
                if (next == null) return;
                if (next == "{")
                {
                    VdfNode obj = new VdfNode { Name = key, Value = null };
                    ParseObject(s, ref pos, obj);
                    target.Children.Add(obj);
                }
                else
                {
                    target.Children.Add(new VdfNode { Name = key, Value = next });
                }
            }
        }
    }
}
