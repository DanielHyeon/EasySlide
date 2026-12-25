using System;
using System.Windows.Media;
using Axicultus.Wpf.Rendering;

namespace Axicultus.Wpf;

public sealed record LiveQueueItem(string Id, string Title, string Kind = LiveItemKinds.Item)
{
    // Identity, not value: the same song or notice is often in a list twice, and selection (the generated
    // SelectedItem setter, the ListBox) and Queue.IndexOf must tell the two entries apart.
    public bool Equals(LiveQueueItem? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public ImageSource? PreviewSource { get; init; }

    public ImageFillMode PreviewFillMode { get; init; } = ImageFillMode.Fit;

    public int SlideNumber { get; init; }

    /// <summary>곡 번호(레거시 SongNumber) — 출력 "곡 번호 표시"(Display Panel) 설정 on 일 때 회중 화면에 표시. 0이면 미표시.</summary>
    public int SongNumber { get; init; }

    /// <summary>저작권(CCLI 등) — 출력 "저작권 표시"(Display Panel) 설정 on 일 때 표시. 비면 미표시.</summary>
    public string Copyright { get; init; } = "";
    public string LicenceAdmin1 { get; init; } = "";
    public string LicenceAdmin2 { get; init; } = "";

    /// <summary>레거시 BOOK_REFERENCE — FrmOptions Reference_Source3(Book Reference) 알림에 사용.</summary>
    public string BookReference { get; init; } = "";

    /// <summary>레거시 USER_REFERENCE — FrmOptions Reference_Source4(User Reference) 알림에 사용.</summary>
    public string UserReference { get; init; } = "";

    /// <summary>다음 예배순서 항목 제목 — 출력 "다음 항목 표시"(Display Panel PrevNext) 설정 on 일 때 표시.
    /// GoLive 시 MainViewModel 이 큐에서 다음 항목 제목을 계산해 얹는다. 마지막 항목이면 빈 문자열 → 미표시.</summary>
    public string NextTitle { get; init; } = "";

    /// <summary>곡 항목의 가사(추가 시점에 적재 — 선택 시 미리보기에 표시). 라이브 큐 콘텐츠 plumbing.</summary>
    public string? Lyrics { get => _lyrics; init => _lyrics = value; }
    private string? _lyrics;

    /// <summary>a125: the row of a text file takes the text its file has now, and the look of an info screen's file (a120). The
    /// one thing of a row that changes in place: the row stays the same object for all who hold it (the selection, the output's
    /// source, the LIVE mark, a drag). Only <c>MainViewModel.RereadTextRows</c> calls it; it draws again what shows them.</summary>
    internal void TakeFile(string? text, string? look, string? fileLook) => (_lyrics, _formatData, _fileFormatData) = (text, look, fileLook);

    /// <summary>What stands in for the words of a row that has none: the title of a typed row or a passage. A row of a file (or
    /// an info screen of the library) is titled after the file, which is nothing for the audience: it has no words.</summary>
    internal string TitleAsWords => string.IsNullOrWhiteSpace(ContentPath) && !Id.StartsWith("infoscreen:", StringComparison.Ordinal)
        && Shell.LiveItemKindMatcher.ResolveExternalTextContentPath(this) is null && !System.IO.Path.IsPathFullyQualified(Title) ? Title : "";

    /// <summary>
    /// The chords of a song as the database keeps them, apart from the lyrics (MSC): "(line;chord;position;...)"
    /// records, the line counted among all lines of <see cref="Lyrics"/> and the position among the characters
    /// of that line. Null or empty for an item without stored chords.
    /// </summary>
    public string? Notations { get; init; }

    /// <summary>
    /// What the display works from: <see cref="Lyrics"/> with the stored chords written on their lines
    /// (<see cref="Shell.LyricsDisplayFormatter.WithStoredChords"/>). The same text as Lyrics without stored chords.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LyricsWithChords => Shell.LyricsDisplayFormatter.WithStoredChords(Lyrics, Notations);

    [System.Text.Json.Serialization.JsonIgnore]
    public string? ProjectedTextPage { get; init; }

    /// <summary>
    /// The part of the font size the projected page is drawn with. Below 1 when the page was cut with a reduced
    /// font because its first line alone is higher than the screen (SongPageLayout, gfLyrics.GetOneScreen).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public double ProjectedFontScale { get; init; } = 1;

    /// <summary>
    /// The projected page was cut into screens by measurement (SongPageLayout: Auto Text Overflow, Bible pages). The
    /// cut is measured with GDI+, the page drawn with WPF's wrapping, which can need a line more: such a page is drawn
    /// smaller when it is too high, never clipped (a066).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsMeasuredPage { get; init; }

    /// <summary>
    /// 곡 절 순서(Sequence) — 절을 [라벨] 마커로 1회 정의하고 "1 C 2 C" 식으로 순서·반복을 지정(레거시 절 순서 모델).
    /// 토큰은 쉼표·공백으로 구분하므로 라벨은 공백 없는 한 단어여야 한다(예: [Verse 1] 은 단일 토큰으로 못 부름 → [V1] 처럼).
    /// 비었거나 라벨과 안 맞으면 가사를 선형으로 페이지네이션(기존 동작). 절 페이지 계산·라이브 투영에 쓰인다.
    /// </summary>
    public string? Sequence
    {
        get;
        init
        {
            try { field = value is null ? null : Axicultus.Module.SongExchangeSequence.FromWpfDatabase(value); }
            catch (System.IO.InvalidDataException) { field = value; } // Unrecognized sequences retain the linear fallback.
        }
    }

    public int? SourceFolderNo { get; init; }
    public Axicultus.Wpf.Data.SongPageLayout? SongLayout { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ProjectedSectionLabel { get; init; }

    /// <summary>
    /// 가사 절 단위 페이지네이션의 현재 페이지 인덱스(0-based).
    /// GoLive 시 이 절만 출력 화면에 보인다(PR B 절 단위 페이지네이션).
    /// PPT 의 SlideNumber 와 대칭: 큐에는 0 으로 두고, 라이브 투영 시 MainViewModel 이 현재 페이지를 얹는다.
    /// </summary>
    public int LyricsPageIndex { get; init; }

    /// <summary>
    /// 곡별 출력 포맷(레거시 v32 FORMATDATA, "code=value>…" 사전). 글자·배경색·정렬·폰트를 담는다.
    /// GoLive 시 파싱돼 그 곡만의 색으로 송출(없으면 운영 기본색). 곡이 아니면 null.
    /// </summary>
    public string? FormatData { get => _formatData; init => _formatData = value; }
    private string? _formatData;

    /// <summary>The look an info screen row got from its .esi file. While FormatData is this one the row has no look of its
    /// own: the list file holds none, and the row follows the file.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? FileFormatData { get => _fileFormatData; init => _fileFormatData = value; }
    private string? _fileFormatData;

    /// <summary>
    /// 항목별 개별 서식 사용(레거시 FrmMain Ind_checkBox "Use Individual Settings"). 기본 true=곡별 FormatData 적용(무회귀).
    /// false 면 이 항목의 FormatData(색·정렬·폰트·배경)를 무시하고 전역 기본 설정으로 송출한다 — 운영자가 항목별로 끌 수 있다.
    /// 라이브 투영(ResolveLiveProjection)에서 false 면 FormatData 를 비워 전역색이 적용되게 한다.
    /// </summary>
    public bool UseIndividualFormatting { get; init; } = true;

    /// <summary>미디어/PPT 항목의 파일 경로(선택 시 해당 VM 의 LoadAsync 디스패치에 사용).</summary>
    public string? ContentPath { get; init; }

    /// <summary>
    /// 코드(악상) 표시 — 출력 "코드 표시"(Show Notations) 설정 on 일 때 true. 가사 줄의 '»' 뒤 코드를
    /// 가사 위 별도 줄로 송출한다(레거시 ShowNotations 대응). 라이브 투영(ResolveLiveProjection) 시 설정값을 얹는다.
    /// 기본 false → 코드 숨김(무회귀). 공지(InfoScreen)·비곡 항목은 가사 포맷을 안 타므로 영향 없음.
    /// </summary>
    public bool ShowNotations { get; init; }

    /// <summary>
    /// 라이브 조옮김 반음 수(레거시 Transpose Up/Down Semi-Tone). 코드 표시가 켜졌을 때 송출 코드를 그만큼
    /// 이동한다(가사·저장 데이터 불변). 0 이면 원조. 라이브 투영 시 MainViewModel 의 현재 조옮김 값을 얹는다.
    /// </summary>
    public int TransposeSemitones { get; init; }

    public int Capo { get; init; }

    /// <summary>
    /// 라이브 투영 시 MainViewModel 이 계산해 얹는 위치 라벨(예: "2/4"). 곡=절 위치, PPT=슬라이드 위치.
    /// 단일 절/슬라이드면 빈 문자열. GoLive 가 스냅샷으로 전달, 출력은 설정 on 일 때만 표시(§7.3-A 인디케이터).
    /// </summary>
    public string PositionLabel { get; init; } = "";

    public override string ToString() => Title;
}
