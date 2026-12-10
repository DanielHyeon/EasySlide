using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static Axicultus.Gf;

namespace Axicultus.Module;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto, Pack = 1)]
public struct SHFILEOPSTRUCT
{
    public IntPtr hwnd;

    public uint wFunc;

    public string pFrom;

    public string pTo;

    public ushort fFlags;

    public int fAnyOperationsAborted;

    public IntPtr hNameMappings;

    [MarshalAs(UnmanagedType.LPWStr)]
    public string lpszProgressTitle;
}

// 포터블 도메인(SongSettingsBase) + GUI/렌더 런타임 상태(WinForms ListView, legacy SongLyrics 배열) (§9.4 / Phase 3 — 상속 분리).
//
// 포터블 상태(텍스트·번호·플래그·배열·SongFormat·ItemSource)는 Axicultus.Core 의 SongSettingsBase 에 있고,
// 이 파생 클래스는 Core 로 옮길 수 없는 결합만 추가한다.
//   - LyricsAndNotationsList: System.Windows.Forms.ListView(가사/코드 측정용 런타임 컨트롤).
//   - Lyrics: legacy SongLyrics(System.Drawing Font 캐시를 가진 렌더 상태) 4개 배열.
//   - Initialise(): static Axicultus.Gf.SetListViewColumns 호출 + SongLyrics 생성.
// 네임스페이스(Axicultus.Module)·이름(SongSettings) 유지 → 기존 사용처 코드 무변경.
public class SongSettings : SongSettingsBase
{
    public ListView LyricsAndNotationsList = new();

    public SongLyrics[] Lyrics = new SongLyrics[4];

    // a067: the "text" of the worship list entry this item was read from (a row typed in Axicultus, WPF, with no
    // file behind it). Set together with Source = WorshipList and used only while Source is WorshipList.
    public string ListEntryText;

    public void Initialise()
    {
        SetListViewColumns(LyricsAndNotationsList, 6);
        Title = "";
        Copyright = "";
        TotalSlides = 0;
        CurSlide = 1;
        SongNumber = 0;
        Book_Reference = "";
        User_Reference = "";
        Capo = -1;
        FirstShowing = true;
        // [죽은 코드 제거 — ADR-0008 후속] 원래 여기서 local SongFormat 을 설정했지만
        // this.Format 에 대입한 적이 없어 전혀 반영되지 않았다(출하 내내 무효). 실제 포맷은
        // 전역 기본값(gfDisplay: UseDefaultFormat 시 Gf.ListFormat.ShowLyrics 등)과 항목의 저장된
        // HeaderData 파싱(gfLyrics: ShowLeftMargin/ShowRightMargin/ShowLyrics/ShowItemTransition)
        // 으로 채워진다. local 을 제거해도 동작 변화 없음(this.Format 은 필드 초기자 new SongFormat() 유지).
        RotateString = "";
        UseDefaultFormat = true;
        CompleteLyrics = "";
        FontSizeFactor = 100;
        Verse2Present = false;
        OutputStyleScreen = false;
        Show_BookName = false;
        Show_LicAdim = true;
        Show_LicAdminInfo1 = "";
        Show_LicAdminInfo2 = "";
        In_LicAdminInfo1 = "";
        In_LicAdminInfo2 = "";
        Lyrics[0] = new SongLyrics();
        Lyrics[1] = new SongLyrics();
        Lyrics[2] = new SongLyrics();
        Lyrics[3] = new SongLyrics();
        Lyrics[0].Initialise();
        Lyrics[1].Initialise();
        Lyrics[2].Initialise();
        Lyrics[3].Initialise();
    }

    /// <summary>
    /// A copy to draw slides from without touching this item (a066: the next item's slides): its own arrays, format,
    /// lyrics regions and lyrics list (the rows cloned; drawing writes its line breaks there). Fonts are shared (the
    /// rendering cache's). The caller disposes the copy's list.
    /// </summary>
    internal SongSettings CopyForDrawing()
    {
        var copy = (SongSettings)MemberwiseClone();
        CopyArrays(copy);
        copy.Format = CloneWithArrays(Format);
        copy.Lyrics = Array.ConvertAll(Lyrics, lyrics => lyrics == null ? null : CloneWithArrays(lyrics));
        copy.LyricsAndNotationsList = new ListView();
        foreach (ColumnHeader column in LyricsAndNotationsList.Columns) copy.LyricsAndNotationsList.Columns.Add((ColumnHeader)column.Clone());
        var rows = new ListViewItem[LyricsAndNotationsList.Items.Count];
        for (int i = 0; i < rows.Length; i++) rows[i] = (ListViewItem)LyricsAndNotationsList.Items[i].Clone();
        copy.LyricsAndNotationsList.Items.AddRange(rows);
        return copy;
    }

    private static readonly System.Reflection.MethodInfo ShallowCopy =
        typeof(object).GetMethod(nameof(MemberwiseClone), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    // A field-by-field copy whose arrays are copies too (the types copied hold values, strings and arrays of them).
    internal static T CloneWithArrays<T>(T source) where T : class
    {
        var copy = (T)ShallowCopy.Invoke(source, null);
        CopyArrays(copy);
        return copy;
    }

    private static void CopyArrays(object copy)
    {
        for (var type = copy.GetType(); type != null; type = type.BaseType)
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                if (field.GetValue(copy) is Array array) field.SetValue(copy, array.Clone());
    }
}
