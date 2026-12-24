using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

namespace DocMe
{
    /// <summary>One material setting as the shader sees it: a single number, or four for a vector or color.</summary>
    internal readonly struct ShaderLockValue
    {
        public readonly bool vector;
        public readonly float x, y, z, w;

        public ShaderLockValue(float value)
        {
            vector = false;
            x = value;
            y = z = w = 0f;
        }

        public ShaderLockValue(float x, float y, float z, float w)
        {
            vector = true;
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public float this[int i] => i == 0 ? x : i == 1 ? y : i == 2 ? z : w;

        /// <summary>Whether every part is a whole number, as in a switch, a choice, a count, black or white.</summary>
        public bool Whole
        {
            get
            {
                for (int i = 0; i < 4; i++)
                    if (this[i] != Math.Floor(this[i]) || Math.Abs(this[i]) > 16777216f)
                        return false;
                return true;
            }
        }
    }

    /// <summary>
    /// The text side of locking a shader. Flatten writes every include of the project into the shader's own text, Lock turns
    /// the declarations of fixed settings into constants. What it does not recognise stays as it is, so a setting that is
    /// declared in an unusual way simply stays adjustable.
    /// </summary>
    internal static class ShaderLockSource
    {
        const int MaxDepth = 64;

        static readonly Regex IncludeLine = new Regex(@"^[ \t]*#[ \t]*include(?<pragmas>_with_pragmas)?[ \t]*""(?<path>[^""\n]*)""[^\n]*", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static readonly Regex PragmaLine = new Regex(@"^[ \t]*#[ \t]*pragma[ \t]+(?<name>\w+)[^\n]*", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static readonly Regex KeywordLine = new Regex(@"^[ \t]*#[ \t]*pragma[ \t]+(?:(?<feature>shader_feature)(?<scope>(?:_local)?(?:_(?:vertex|fragment|hull|domain|geometry|raytracing))?)|multi_compile(?<scope>_local(?:_(?:vertex|fragment|hull|domain|geometry|raytracing))?))(?<names>(?:[ \t]+\w+)*)[ \t]*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static readonly Regex DirectiveLine = new Regex(@"^[ \t]*#(?:[^\n]*\\\n)*[^\n]*", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static readonly Regex Program = new Regex(@"\b(?:CGPROGRAM|CGINCLUDE|HLSLPROGRAM|HLSLINCLUDE)\b(?<code>.*?)\b(?:ENDCG|ENDHLSL)\b", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        static readonly Regex Token = new Regex(@"[{}]|\b(?:CBUFFER_START|CBUFFER_END|UNITY_INSTANCING_BUFFER_START|UNITY_INSTANCING_BUFFER_END)\b|(?<![\w.])(?<uniform>uniform\s+)?(?<type>float|half|fixed|int|uint|min16float|min10float|min16int|min12int|min16uint)(?<size>[1-4])?\s+(?<names>[A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)\s*;", RegexOptions.CultureInvariant);
        static readonly Regex BranchHint = new Regex(@"\[\s*(?:branch|flatten)\s*\](?=\s*if\s*(?<open>\())", RegexOptions.CultureInvariant);
        static readonly Regex Macro = new Regex(@"^[ \t]*#[ \t]*define[ \t]+(?<name>[A-Za-z_]\w*)(?:[ \t]+(?<body>[^\n\\]*))?$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        static readonly Regex Constant = new Regex(@"\bstatic\s+const\s+\w+\s+(?<name>[A-Za-z_]\w*)\s*=", RegexOptions.CultureInvariant);
        static readonly Regex TypeOrFunction = new Regex(@"^(?:(?:float|half|fixed|int|uint|bool)[1-4]?|true|false|abs|all|any|ceil|floor|frac|lerp|max|min|round|saturate|sign|step)$", RegexOptions.CultureInvariant);
        static readonly Regex Word = new Regex(@"(?<![\w.])[A-Za-z_]\w*", RegexOptions.CultureInvariant);
        static readonly Regex ShaderName = new Regex(@"\bShader\s*(?<name>""[^""\n]*"")", RegexOptions.CultureInvariant);
        static readonly Regex CustomEditor = new Regex(@"\bCustomEditor(?:ForRenderPipeline)?\s*""[^""\n]*""(?:\s*""[^""\n]*"")?", RegexOptions.CultureInvariant);

        /// <summary>The shader file with every include of the project written in. Unity's own includes stay as they are.</summary>
        public static string Flatten(string shaderPath) => Flatten(Read(shaderPath), shaderPath, new List<string> { shaderPath }, true);

        static string Flatten(string text, string path, List<string> open, bool keepPragmas)
        {
            string masked = Mask(text);
            var edits = new List<Edit>();
            if (!keepPragmas)
                // Unity ignores these in an ordinary include file; written into the shader they would start to count.
                foreach (Match pragma in PragmaLine.Matches(masked))
                    if (pragma.Groups["name"].Value != "warning" && pragma.Groups["name"].Value != "pack_matrix")
                        edits.Add(new Edit(pragma.Index, pragma.Length, ""));
            foreach (Match include in IncludeLine.Matches(masked))
            {
                var name = include.Groups["path"];
                string file = Resolve(text.Substring(name.Index, name.Length), path);
                if (file == null)
                    continue;
                if (open.Count > MaxDepth)
                    throw new InvalidDataException("the includes of " + open[0] + " go too deep");
                string inner = "";
                if (!open.Contains(file))
                {
                    open.Add(file);
                    string source = Read(file);
                    inner = Flatten(source, file, open, include.Groups["pragmas"].Success);
                    open.RemoveAt(open.Count - 1);
                    if (PragmaLine.Matches(Mask(source)).Cast<Match>().Any(m => m.Groups["name"].Value == "once"))
                    {
                        string guard = "DOCME_LOCK_ONCE_" + ShaderLocker.Hash(file).ToUpperInvariant();
                        inner = "#ifndef " + guard + "\n#define " + guard + "\n" + inner + "\n#endif";
                    }
                }
                edits.Add(new Edit(include.Index, include.Length, "\n" + inner + "\n"));
            }
            return Apply(text, edits);
        }

        /// <summary>The project path of an include, or null for one that Unity brings itself.</summary>
        static string Resolve(string include, string from)
        {
            string path = include.Replace('\\', '/');
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) && !path.StartsWith("Packages/", StringComparison.Ordinal))
                path = Path.GetDirectoryName(from).Replace('\\', '/') + "/" + path;
            var parts = new List<string>();
            foreach (string part in path.Split('/'))
            {
                if (part == ".." && parts.Count > 0)
                    parts.RemoveAt(parts.Count - 1);
                else if (part != "." && part.Length > 0)
                    parts.Add(part);
            }
            path = string.Join("/", parts);
            return File.Exists(FileUtil.GetPhysicalPath(path)) ? path : null;
        }

        static string Read(string path) => File.ReadAllText(FileUtil.GetPhysicalPath(path)).Replace("\r\n", "\n").Replace('\r', '\n');

        /// <summary>
        /// The flattened shader under another name, with each given setting declared as a constant.
        /// Of the keywords only a material can set, just the ones in <paramref name="keywords"/> are left, so an upload
        /// compiles the shader once instead of with and without each. <paramref name="written"/> gets the names that were
        /// really written in.
        /// </summary>
        public static string Lock(string text, string name, IReadOnlyDictionary<string, ShaderLockValue> values, ICollection<string> keywords = null, ISet<string> written = null)
        {
            var locked = new HashSet<string>();
            string masked = Mask(text);
            var edits = new List<Edit>();
            var title = ShaderName.Match(masked);
            if (!title.Success)
                throw new InvalidDataException("the file has no Shader block");
            edits.Add(new Edit(title.Groups["name"].Index, title.Groups["name"].Length, "\"" + name + "\""));
            foreach (Match editor in CustomEditor.Matches(masked))
                edits.Add(new Edit(editor.Index, editor.Length, ""));

            string code = DirectiveLine.Replace(masked, m => Blank(m.Value));
            foreach (Match program in Program.Matches(masked))
            {
                var body = program.Groups["code"];
                if (keywords != null)
                    foreach (Match m in KeywordLine.Matches(masked.Substring(0, body.Index + body.Length), body.Index))
                        FixKeywords(m, keywords, edits);
                int depth = 0;
                for (var m = Token.Match(code, body.Index, body.Length); m.Success; m = m.NextMatch())
                {
                    if (m.Value == "{" || m.Value.EndsWith("BUFFER_START", StringComparison.Ordinal))
                        depth++;
                    else if (m.Value == "}" || m.Value.EndsWith("BUFFER_END", StringComparison.Ordinal))
                        depth = Math.Max(0, depth - 1);
                    else if (depth == 0 && !FollowsWord(code, m.Index, body.Index))
                    {
                        string declaration = Declare(m, values, locked);
                        if (declaration != null)
                            edits.Add(new Edit(m.Index, m.Length, declaration));
                    }
                }
            }
            // The compiler hands the hint of an if it can already decide to the last if inside, and stops with X3524 when
            // that one has a hint of its own.
            var fixedWords = new HashSet<string>(locked);
            fixedWords.UnionWith(Constant.Matches(code).Cast<Match>().Select(m => m.Groups["name"].Value));
            var macros = Macro.Matches(masked).Cast<Match>().ToLookup(m => m.Groups["name"].Value, m => m.Groups["body"].Value);
            foreach (Match hint in BranchHint.Matches(code))
                if (IsFixed(code, hint.Groups["open"].Index, fixedWords, macros))
                    edits.Add(new Edit(hint.Index, hint.Length, ""));
            written?.UnionWith(locked);
            return Apply(text, edits);
        }

        /// <summary>
        /// Leaves one version of a keyword line: the keyword the material has on, or the one Unity falls back to. A line the
        /// material answers with two keywords stays as it is.
        /// </summary>
        static void FixKeywords(Match line, ICollection<string> keywords, List<Edit> edits)
        {
            var names = line.Groups["names"].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var on = names.Where(keywords.Contains).ToList();
            if (names.Length == 0 || on.Count > 1)
                return;
            bool alone = names.Length == 1 && line.Groups["feature"].Success;
            string keep = on.Count == 1 ? on[0] : alone || names[0].All(c => c == '_') ? null : names[0];
            edits.Add(new Edit(line.Index, line.Length, keep == null ? "" : "#pragma multi_compile" + line.Groups["scope"].Value + " " + keep));
        }

        /// <summary>Whether the condition in these parentheses only asks for settings that are numbers now, and for other constants.</summary>
        static bool IsFixed(string code, int open, ICollection<string> known, ILookup<string, string> macros)
        {
            int depth = 0, end = open;
            for (; end < code.Length; end++)
            {
                if (code[end] == '(')
                    depth++;
                else if (code[end] == ')' && --depth == 0)
                    break;
            }
            return AllFixed(code.Substring(open, end - open), known, macros, 0);
        }

        static bool AllFixed(string text, ICollection<string> known, ILookup<string, string> macros, int depth)
            => depth < 8 && Word.Matches(text).Cast<Match>().Select(m => m.Value).All(word => known.Contains(word) || TypeOrFunction.IsMatch(word)
                || macros.Contains(word) && macros[word].All(body => AllFixed(body, known, macros, depth + 1)));

        /// <summary>A word right before the type (static, const, a macro) means this is not a plain setting.</summary>
        static bool FollowsWord(string code, int index, int start)
        {
            for (int i = index - 1; i >= start; i--)
                if (!char.IsWhiteSpace(code[i]))
                    return char.IsLetterOrDigit(code[i]) || code[i] == '_';
            return false;
        }

        static string Declare(Match m, IReadOnlyDictionary<string, ShaderLockValue> values, ISet<string> locked)
        {
            string type = m.Groups["type"].Value;
            bool whole = type.IndexOf("int", StringComparison.Ordinal) >= 0;
            int size = m.Groups["size"].Success ? m.Groups["size"].Value[0] - '0' : 0;
            string full = type + m.Groups["size"].Value;
            var text = new StringBuilder();
            bool any = false;
            foreach (string raw in m.Groups["names"].Value.Split(','))
            {
                string name = raw.Trim();
                if (text.Length > 0)
                    text.Append(' ');
                if (values.TryGetValue(name, out var value) && Fits(value, size, whole))
                {
                    text.Append("static const ").Append(full).Append(' ').Append(name).Append(" = ").Append(Literal(value, full, size, whole)).Append(';');
                    locked.Add(name);
                    any = true;
                }
                else
                {
                    text.Append(m.Groups["uniform"].Value.Length > 0 ? "uniform " : "").Append(full).Append(' ').Append(name).Append(';');
                }
            }
            return any ? text.ToString() : null;
        }

        static bool Fits(ShaderLockValue value, int size, bool whole)
        {
            for (int i = 0; i < 4; i++)
                if (float.IsNaN(value[i]) || float.IsInfinity(value[i]))
                    return false;
            return value.vector == size > 1 && (!whole || value.Whole);
        }

        static string Literal(ShaderLockValue value, string type, int size, bool whole)
        {
            if (size <= 1)
                return Number(value.x, whole);
            return type + "(" + string.Join(", ", Enumerable.Range(0, size).Select(i => Number(value[i], whole))) + ")";
        }

        /// <summary>Nine digits give the same float back. A dot is the decimal sign in every language of the PC.</summary>
        static string Number(float value, bool whole)
        {
            if (whole)
                return ((long)value).ToString(CultureInfo.InvariantCulture);
            string text = value.ToString("G9", CultureInfo.InvariantCulture);
            return text.IndexOfAny(new[] { '.', 'E' }) >= 0 ? text : text + ".0";
        }

        /// <summary>The same text with comments and the inside of strings as spaces, so a search only finds code.</summary>
        internal static string Mask(string text)
        {
            var masked = text.ToCharArray();
            int i = 0;
            while (i < masked.Length)
            {
                char c = masked[i];
                char next = i + 1 < masked.Length ? masked[i + 1] : '\0';
                if (c == '/' && next == '/')
                {
                    while (i < masked.Length && masked[i] != '\n')
                        masked[i++] = ' ';
                }
                else if (c == '/' && next == '*')
                {
                    int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? masked.Length : end + 2;
                    for (; i < end; i++)
                        if (masked[i] != '\n')
                            masked[i] = ' ';
                }
                else if (c == '"')
                {
                    for (i++; i < masked.Length && masked[i] != '"' && masked[i] != '\n'; i++)
                        masked[i] = ' ';
                    i++;
                }
                else
                {
                    i++;
                }
            }
            return new string(masked);
        }

        static string Blank(string text) => new string(text.Select(c => c == '\n' ? '\n' : ' ').ToArray());

        readonly struct Edit
        {
            public readonly int index, length;
            public readonly string text;

            public Edit(int index, int length, string text)
            {
                this.index = index;
                this.length = length;
                this.text = text;
            }
        }

        static string Apply(string text, List<Edit> edits)
        {
            var result = new StringBuilder(text.Length);
            int at = 0;
            foreach (var edit in edits.OrderBy(e => e.index))
            {
                result.Append(text, at, edit.index - at).Append(edit.text);
                at = edit.index + edit.length;
            }
            return result.Append(text, at, text.Length - at).ToString();
        }
    }
}
