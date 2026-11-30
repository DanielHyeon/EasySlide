using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// The words of lines read without spaces, set apart by the Kiwi morphological analyzer (a057): where a new word begins
// is told from the parts of speech Kiwi finds. The rules are those of Kiwi's Python package (kiwipiepy 0.25.1,
// Kiwi.space), which Kiwi's C library does not offer; with the same library and model they give the same spaces.
internal static partial class KiwiSpacer
{
    private const string Library = "kiwi";
    // The library's defaults: allomorphs as one, its default, typo and multi-word dictionaries (KIWI_BUILD_DEFAULT).
    private const int BuildDefault = 15;
    // KIWI_MATCH_ALL: addresses, tags, serial numbers and emoji as one piece each, a final consonant added to an ending apart.
    private const int MatchAll = 0x3F | 1 << 23;

    [StructLayout(LayoutKind.Sequential)]
    private struct AnalyzeOption
    {
        public int MatchOptions;
        public nint Blocklist;
        public int OpenEnding, AllowedDialects;
        public float DialectCost;
        public nint TypoTransformer;
        public float TypoThreshold;
    }

    // (kiwi_token_info_t: only the place and the length are read)
    [StructLayout(LayoutKind.Sequential)]
    private struct TokenInfo
    {
        public uint ChrPosition, WordPosition, SentPosition, LineNumber;
        public ushort Length;
        public byte Tag, SenseOrScript;
        public float Score, TypoCost;
        public uint TypoFormId, PairedToken, SubSentPosition;
        public ushort Dialect;
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] private static partial nint kiwi_init(string modelPath, int threads, int options, int dialects);
    [LibraryImport(Library)] private static partial nint kiwi_error();
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)] private static partial nint kiwi_analyze_w(nint kiwi, string text, int topN, AnalyzeOption option, nint pretokenized);
    [LibraryImport(Library)] private static partial int kiwi_res_word_num(nint result, int index);
    [LibraryImport(Library)] private static partial nint kiwi_res_token_info(nint result, int index, int number);
    [LibraryImport(Library)] private static partial nint kiwi_res_form_w(nint result, int index, int number);
    [LibraryImport(Library)] private static partial nint kiwi_res_tag(nint result, int index, int number);
    [LibraryImport(Library)] private static partial int kiwi_res_close(nint result);
    [LibraryImport(Library)] private static partial int kiwi_close(nint kiwi);

    // Parts of speech between which a word begins (the tag before, a space, the tag after).
    [GeneratedRegex(@"^(?:(?:[^SUWX]|X[RS]|S[EH]).* (?:[NMI]|V[VAX]|VCN|XR|XPN|S[WLHN])|SN (?:[MI]|N[PR]|NN[GP]|V[VAX]|VCN|XR|XPN|S[WH])|(?:S[FPL]).* (?:[NMI]|V[VAX]|VCN|XR|XPN|S[WH]))")]
    private static partial Regex WordBegins();
    [GeneratedRegex(@"\s+")] private static partial Regex White();

    /// <summary>
    /// Reads lines from the standard input and writes them, their words set apart, as one JSON array of strings.
    /// folder holds kiwi.dll and the model's files. Exit codes: 0 done, 4 Kiwi could not be loaded.
    /// </summary>
    internal static int Run(string folder)
    {
        nint kiwi;
        try
        {
            nint library = NativeLibrary.Load(Path.Combine(folder, "kiwi.dll"));
            NativeLibrary.SetDllImportResolver(typeof(KiwiSpacer).Assembly, (name, _, _) => name == Library ? library : 0);
            kiwi = kiwi_init(folder, 1, BuildDefault, 0);
            if (kiwi == 0) throw new InvalidOperationException(Marshal.PtrToStringUTF8(kiwi_error()) ?? "kiwi_init failed");
        }
        catch (Exception error) when (error is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Kiwi not loaded from '{folder}': {error.Message}");
            return 4;
        }
        try
        {
            using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            var spaced = new List<string>();
            while (input.ReadLine() is { } line) spaced.Add(Space(kiwi, line));
            Console.Out.Write(JsonSerializer.Serialize(spaced));
            return 0;
        }
        finally { kiwi_close(kiwi); }
    }

    // The line with a space where a word begins (kiwipiepy's Kiwi.space, statement by statement). A line Kiwi cannot
    // analyze is given back as it is.
    private static string Space(nint kiwi, string raw)
    {
        if (raw.Length == 0) return raw;
        nint result = kiwi_analyze_w(kiwi, raw, 1, new AnalyzeOption { MatchOptions = MatchAll }, 0);
        if (result == 0) return raw;
        try
        {
            int count = kiwi_res_word_num(result, 0);
            var tokens = new (int Start, int End, string Tag, string Form)[Math.Max(0, count)];
            for (int i = 0; i < tokens.Length; i++)
            {
                var info = Marshal.PtrToStructure<TokenInfo>(kiwi_res_token_info(result, 0, i));
                tokens[i] = ((int)info.ChrPosition, (int)info.ChrPosition + info.Length,
                    Marshal.PtrToStringUTF8(kiwi_res_tag(result, 0, i)) ?? "", Marshal.PtrToStringUni(kiwi_res_form_w(result, 0, i)) ?? "");
            }
            var spaced = new StringBuilder(raw.Length + tokens.Length);
            int last = 0;
            string? before = null;
            for (int i = 0; i < tokens.Length; i++)
            {
                var (start, end, tag, form) = tokens[i];
                bool joined = tag == "VX" && "하지".Contains(form); // (the helping verbs "hada" and "jida" are written on)
                if (last < start)
                {
                    string between = raw[last..start];
                    bool ending = tag.StartsWith('E') || tag.StartsWith('J') || tag.StartsWith("XS") || joined || before == "SN" && tag == "NNB";
                    spaced.Append(ending ? White().Replace(between, "") : between);
                    last = start;
                }
                if (before != null && !joined && WordBegins().IsMatch(before + " " + tag) && spaced.Length > 0 && !char.IsWhiteSpace(spaced[^1]))
                    spaced.Append(' ');
                if (last < end)
                    spaced.Append(tag.StartsWith("NN") && (i + 1 >= tokens.Length || end <= tokens[i + 1].Start) ? form : White().Replace(raw[last..end], ""));
                last = end;
                before = tag;
            }
            if (last < raw.Length) spaced.Append(raw[last..]);
            return spaced.ToString();
        }
        finally { kiwi_res_close(result); }
    }
}
