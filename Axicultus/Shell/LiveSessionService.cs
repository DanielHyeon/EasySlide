using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;

namespace Axicultus.Wpf.Shell;

public sealed record OutputAlert(string Text, bool Flash, bool Scroll, bool Transparent, DateTimeOffset? ExpiresAt = null);

public sealed record LiveSessionSnapshot(
    LiveState State,
    string CurrentItemTitle,
    string OutputMonitorName,
    bool IsBlackout,
    string CurrentItemKind = "",
    // 라이브 큐 항목의 미리보기 이미지(슬라이드 썸네일 등).
    // 라이브가 아니거나 미리보기가 없는 항목은 null. OutputWindow는 이 값을 받아
    // SetContentAsset()으로 송출 화면 콘텐츠 슬롯에 적용한다.
    ImageSource? CurrentItemPreviewSource = null,
    ImageFillMode CurrentItemPreviewFillMode = ImageFillMode.Fit,
    int CurrentItemPreviewPixelWidth = 0,
    int CurrentItemPreviewPixelHeight = 0,
    // 라이브 곡 항목의 가사 본문(출력 화면 중앙에 텍스트로 송출). 곡이 아니거나 가사가 없으면 빈 문자열.
    // PPT/미디어처럼 미리보기 이미지로 송출되는 항목은 이 값이 비어 있고, 곡은 반대로 이미지가 비고 본문이 찬다.
    // 이중 언어 곡에서는 이 값이 Region1(주 언어), CurrentItemBodyText2 가 Region2(보조 언어)다.
    string CurrentItemBodyText = "",
    // 이중 언어([region 2]) 곡의 Region2(보조 언어) 본문. 단일 영역 곡·비곡은 빈 문자열(무회귀).
    string CurrentItemBodyText2 = "",
    // 비우기(Clear) 모드 — State=Hidden 이면서 IsBlackout=false 일 때 콘텐츠는 감추되 배경은 유지(레거시 LiveClear).
    // IsBlackout(완전 검정)과 상호 배타. 기본 false. 출력 렌더러가 Cleared 씬으로 해석한다.
    bool IsCleared = false,
    // 위치 라벨(예: "2/4") — 곡 절/PPT 슬라이드 위치. 단일이면 빈 문자열. 출력은 설정 on 일 때만 표시(§7.3-A).
    string CurrentItemPositionLabel = "",
    // 현재 가사 절 페이지 인덱스(0=첫 절). 제목 헤딩 "첫 화면만" 표시 판정에 쓰임(§7.3-A). 곡이 아니면 0.
    int CurrentLyricsPageIndex = 0,
    // 현재 항목의 곡 번호(출력 "곡 번호 표시" 설정 on 일 때 표시). 곡이 아니거나 번호가 없으면 0.
    int CurrentItemNumber = 0,
    // 현재 항목의 저작권(출력 "저작권 표시" 설정 on 일 때 표시). 곡이 아니거나 저작권이 없으면 빈 문자열.
    string CurrentItemCopyright = "",
    // 레거시 BOOK_REFERENCE/USER_REFERENCE — Reference alert source 3/4 에 사용.
    string CurrentItemBookReference = "",
    string CurrentItemUserReference = "",
    // 다음 예배순서 항목 제목(출력 "다음 항목 표시" 설정 on 일 때 표시). 마지막 항목이면 빈 문자열.
    string CurrentItemNextTitle = "",
    // 곡별 FormatData(레거시 v32)에서 디코드한 region1 글자색(ARGB). 있으면 출력 렌더러가 운영 기본 글자색 대신 사용.
    // FormatData 가 없거나 글자색 항목(29)이 없으면 null → 기본색 유지(무회귀).
    int? OverrideTextColorArgb = null,
    // 곡별 FormatData region2 글자색(30). 이중 언어 곡의 Region2 본문 색. 없으면 null → Region1 색(또는 기본색) 사용.
    int? OverrideTextColorArgb2 = null,
    // 곡별 FormatData region1 배경색(ARGB). 있으면 운영 기본 배경색 대신 사용(솔리드). 없으면 null.
    int? OverrideBackgroundColorArgb = null,
    // 곡별 FormatData region1 가로 정렬(31). 있으면 운영 기본 정렬 대신 사용. 없으면 null.
    LyricsTextAlignment? OverrideTextAlignment = null,
    // 곡별 FormatData region2 가로 정렬(32). 이중 언어 Region2 본문 정렬. 없으면 null → Region1 정렬 추종.
    LyricsTextAlignment? OverrideTextAlignment2 = null,
    // 곡별 FormatData region1 폰트명(43). 있으면 운영/테마 기본 글꼴 대신 사용. 비었으면 null → 기본 글꼴 상속(무회귀).
    string? OverrideFontName = null,
    // 곡별 FormatData region1 폰트 크기(47). 레거시 pt 를 WPF px(DIP)로 변환해 싣는다. 없으면 null → 기본 크기 유지.
    int? OverrideFontSizePx = null,
    // 곡별 FormatData region2 폰트명(44)·크기(48). 이중 언어 Region2 본문 글꼴. 없으면 null → Region1 글꼴 추종.
    string? OverrideFontName2 = null,
    int? OverrideFontSizePx2 = null,
    // 곡별 FormatData 배경 이미지 경로(61). 있으면 출력이 색 배경 대신(위에) 이미지를 표시. 없으면 null → 색 배경 유지.
    // 경로 해석·이미지 로딩은 출력 VM 이 담당(렌더러는 순수). 비었으면 null.
    string? OverrideBackgroundImagePath = null,
    LyricsBackgroundMode? OverrideBackgroundImageMode = null,
    // 곡별 FormatData 글꼴 효과 비트(41) — region1/region2 굵게·기울임을 영역별로 출력에 적용한다.
    // null = 설정(전역) 추종, true = 그 영역만 굵게/기울임. 레거시 비트는 "켜기"만 표현하므로 "끄기"는 전역을 따른다.
    // Region2 값이 null 이면 Region1 효과를 추종한다(색·정렬·글꼴 추종과 동일 규칙, 해석은 OutputRenderer 가 담당).
    bool? OverrideBold1 = null,
    bool? OverrideItalic1 = null,
    bool? OverrideBold2 = null,
    bool? OverrideItalic2 = null,
    // 밑줄 비트(41 bit2/bit5) — null=전역(Region1)/Region1 추종, true=그 영역 밑줄.
    bool? OverrideUnderline1 = null,
    bool? OverrideUnderline2 = null,
    // 현재 송출 중인 절이 후렴([C]/[Chorus]/[후렴])인지 — "강조 후렴만"(ChorusOnly) 효과 판정용. 곡이 아니거나 라벨 없으면 false.
    bool CurrentPageIsChorus = false,
    // 현재 송출 절의 섹션 라벨(예: "1절", "후렴", "Verse 2") — "절 헤딩"(FrmMain Def_Head All) 표시용.
    // 곡이 아니거나 라벨이 없으면 빈 문자열. 라벨↔페이지가 어긋나면(이중언어 머리말 절 등) 빈 문자열로 안전 처리.
    string CurrentSectionLabel = "",
    // 현재 송출 항목의 식별자(LiveQueueItem.Id). 출력 VM 이 "항목이 바뀌었는지(곡→곡)" vs "같은 항목 안에서
    // 절·슬라이드만 바뀌었는지"를 구분해 전환 효과(항목 전환 vs 슬라이드 전환)를 달리 적용하는 데 쓴다. 비-라이브면 빈 문자열.
    string CurrentItemId = "",
    // FrmMain OutputTextBoxLM/OutputBtnLMSend: 현재 송출 항목을 유지한 채 Lyrics Monitor 상단 알림줄에 표시할 임시 메시지.
    // 항목 자체를 Notice로 바꾸지 않는 별도 오버레이 상태다.
    string LyricsAlertMessage = "",
    // FrmMain OutputBtnRefAlert/QueryShowActive: 현재 송출 내용을 유지한 채 구절/제목 알림 오버레이만 토글한다.
    bool IsReferenceAlertVisible = false,
    string ReferenceAlertText = "",
    LyricsVerticalAlignment? OverrideVerticalAlignment = null,
    int? OverrideBodyLeftMargin = null,
    int? OverrideBodyRightMargin = null,
    int? OverrideBodyBottomMargin = null,
    bool IsExternalTextPage = false,
    OutputAlert? MessageAlert = null,
    OutputAlert? ParentalAlert = null,
    Library.ItemDisplayFormat? ItemDisplay = null,
    Data.SongPageLayout? SongLayout = null,
    string? PptPath = null,
    int PptSlideNumber = 0,
    string LicenceAdmin1 = "",
    string LicenceAdmin2 = "")
{
    public sealed record StageText(string Lyrics, string WithChords, int[] ChordLines);
    public StageText? StageRegion1 { get; init; }
    public StageText? StageRegion2 { get; init; }
    public int[] NotationLines { get; init; } = [];
    public int[] NotationLines2 { get; init; } = [];
    // The part of the font size the body of region 1 is drawn with (LiveQueueItem.ProjectedFontScale), and whether
    // the body of region 1 / region 2 is drawn as large as fits its room instead of being clipped.
    public double BodyFontScale { get; init; } = 1;
    public bool ShrinkBody { get; init; }
    public bool ShrinkBody2 { get; init; }
    // The item's own transitions (FormatData 72 and 73, by name); null or unknown to this app = the list's (a127).
    public string? ItemTransitionName { get; init; }
    public string? SlideTransitionName { get; init; }

    public static LiveSessionSnapshot Off { get; } = new(
        LiveState.Off,
        string.Empty,
        string.Empty,
        IsBlackout: false);
}

public sealed class LiveSessionChangedEventArgs(LiveSessionSnapshot snapshot) : EventArgs
{
    public LiveSessionSnapshot Snapshot { get; } = snapshot;
}

public interface ILiveSessionService
{
    event EventHandler<LiveSessionChangedEventArgs>? SessionChanged;

    LiveSessionSnapshot Current { get; }

    void GoLive(LiveQueueItem item, string outputMonitorName);
    void UpdateHiddenContent(LiveQueueItem item, string outputMonitorName);
    void HideOutput(bool blackout);
    void ClearOutput();
    void Restore();

    // Black and Clear as two independent switches, as FrmMain's ShowLiveBlack / ShowLiveClear: turning one off
    // leaves the other on. The defaults serve implementations that only know the exclusive calls above.
    void SetBlackout(bool on)
    {
        if (on) HideOutput(blackout: true);
        else Restore();
    }

    void SetCleared(bool on)
    {
        if (on) ClearOutput();
        else Restore();
    }
    void Refresh();
    void SetLyricsAlertMessage(string text);
    void SetAudienceAlert(bool parental, OutputAlert? alert);
    void SetReferenceAlert(bool visible, string text);
    void Stop();
}

public sealed class LiveSessionService : ILiveSessionService
{
    public event EventHandler<LiveSessionChangedEventArgs>? SessionChanged;

    public LiveSessionSnapshot Current { get; private set; } = LiveSessionSnapshot.Off;

    public void GoLive(LiveQueueItem item, string outputMonitorName)
    {
        ArgumentNullException.ThrowIfNull(item);

        Update(CreateSnapshot(Current,
            item,
            outputMonitorName,
            LiveState.Active,
            isBlackout: false,
            isCleared: false));
    }

    public void UpdateHiddenContent(LiveQueueItem item, string outputMonitorName)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Current.State != LiveState.Hidden)
        {
            return;
        }

        Update(CreateSnapshot(Current,
            item,
            outputMonitorName,
            LiveState.Hidden,
            Current.IsBlackout,
            Current.IsCleared));
    }

    internal static LiveSessionSnapshot CreateSnapshot(
        LiveSessionSnapshot previous,
        LiveQueueItem item,
        string outputMonitorName,
        LiveState state,
        bool isBlackout,
        bool isCleared)
    {
        var (pixelWidth, pixelHeight) = ExtractPixelDimensions(item.PreviewSource);
        // 곡별 FormatData(레거시 v32)를 디코드해 region1 글자·배경색을 오버라이드로 싣는다(미리보기와 동일 규약).
        // 곡이 아니거나 색 항목이 없으면 null → 출력은 운영 기본색을 그대로 쓴다.
        var format = Library.SongFormatData.Parse(item.FormatData);
        string body = ComputeBodyText(item), body2 = ComputeBodyText2(item);
        bool hasChords = LiveItemKindMatcher.IsSong(item.Kind) && (item.ProjectedTextPage ?? item.LyricsWithChords)?.Contains('»') == true;
        LiveSessionSnapshot.StageText? StageContent(string displayed, Func<LiveQueueItem,string> project, LiveSessionSnapshot.StageText? shown)
        {
            if (!hasChords || displayed.Length == 0) return null;
            string other = project(item with { ShowNotations = !item.ShowNotations });
            string withChords = item.ShowNotations ? displayed : other;
            string plain = item.ShowNotations ? other : displayed;
            // The same text keeps its object: its lines are an array, which would make two equal snapshots differ.
            if (shown?.Lyrics == plain && shown.WithChords == withChords) return shown;
            return withChords != plain ? new(plain, withChords, FindNotationLines(withChords, plain)) : null;
        }
        bool chorus = ComputeCurrentPageIsChorus(item);
        // Axicultuss ignores a deck's transitions; what a file holds for a kind the panel cannot set was chosen by nobody (a127).
        bool ownTransitions = LiveItemKindMatcher.IsPerItemFormattable(item);
        bool twoLanguageSong = LiveItemKindMatcher.IsSong(item.Kind) && body2.Length > 0;
        var stage1 = StageContent(body, ComputeBodyText, previous.StageRegion1);
        var stage2 = StageContent(body2, ComputeBodyText2, previous.StageRegion2);
        return new LiveSessionSnapshot(
            state,
            item.Title,
            outputMonitorName,
            IsBlackout: isBlackout,
            item.Kind,
            item.PreviewSource,
            item.PreviewFillMode,
            pixelWidth,
            pixelHeight,
            // 곡 항목이면 현재 절(LyricsPageIndex)을, 그 외(PPT/미디어 등)는 빈 본문을 싣는다.
            // 원시 가사의 작성 마커( [1], [~코드] 등 )는 회중 화면에 보이면 안 되므로 표시용으로 정리한다.
            // LyricsPageIndex=0 이면 첫 절, GoLive 호출 전에 MainViewModel 이 현재 페이지를 얹어 전달한다.
            // 이중 언어([region 2]) 곡이면 Region1·Region2 를 각각 싣는다(출력이 영역별 스타일로 동시 송출).
            CurrentItemBodyText: body,
            CurrentItemBodyText2: body2,
            IsCleared: isCleared,
            CurrentItemPositionLabel: item.PositionLabel,
            // 현재 절 인덱스도 실어 출력 렌더러가 "제목 헤딩 첫 화면만" 표시를 판정하게 한다(§7.3-A).
            CurrentLyricsPageIndex: item.LyricsPageIndex,
            // 곡 번호(출력 "곡 번호 표시" 설정 on 일 때 표시).
            CurrentItemNumber: item.SongNumber,
            // 저작권(출력 "저작권 표시" 설정 on 일 때 표시).
            CurrentItemCopyright: item.Copyright,
            LicenceAdmin1: item.LicenceAdmin1,
            LicenceAdmin2: item.LicenceAdmin2,
            CurrentItemBookReference: item.BookReference,
            CurrentItemUserReference: item.UserReference,
            // 다음 항목 제목(출력 "다음 항목 표시" 설정 on 일 때 표시).
            CurrentItemNextTitle: item.NextTitle,
            // 곡별 색(있으면) — 렌더러가 Live 일 때 운영 기본색 대신 적용.
            OverrideTextColorArgb: format?.TextColorArgb1,
            // 이중 언어 Region2 글자색(30) — 있으면 Region2 본문에 적용(없으면 Region1 색 추종).
            OverrideTextColorArgb2: format?.TextColorArgb2,
            OverrideBackgroundColorArgb: format?.BackgroundColorArgb1,
            // 곡별 가로 정렬(있으면) — 레거시 1=왼쪽/2=가운데/3=오른쪽.
            OverrideTextAlignment: MapAlignment(format?.Alignment1),
            // region2 정렬(32) — 이중 언어 Region2 본문에 적용(없으면 Region1 정렬 추종).
            OverrideTextAlignment2: MapAlignment(format?.Alignment2),
            // 곡별 글꼴명(43)·크기(47, region1). 폰트명은 비면 null(테마 상속), 크기는 레거시 pt→px 변환.
            OverrideFontName: NormalizeFontName(format?.FontName1) ?? NormalizeFontName(item.SongLayout?.FontName),
            OverrideFontSizePx: LegacyPointToPixel(format?.FontSize1 ?? item.SongLayout?.FontPoints),
            // region2 글꼴명(44)·크기(48) — 이중 언어 Region2 본문에 적용(없으면 Region1 글꼴 추종).
            OverrideFontName2: NormalizeFontName(format?.FontName2) ?? item.SongLayout?.Field("FontName1"),
            OverrideFontSizePx2: LegacyPointToPixel(format?.FontSize2 ?? item.SongLayout?.Integer("Size1")),
            // 곡별 배경 이미지(61). 비었으면 null(색 배경 유지). 경로 해석·로딩은 출력 VM 이 담당.
            OverrideBackgroundImagePath: NormalizeImagePath(format?.BackgroundImagePath),
            OverrideBackgroundImageMode: format?.BackgroundImageMode,
            // 굵게/기울임 비트(41) — 켜진 영역만 true, 없으면 null(전역/Region1 추종). 출력이 영역별로 적용한다.
            OverrideBold1: format?.StyleFlag(secondary: false, chorus, 1),
            OverrideItalic1: format?.StyleFlag(secondary: false, chorus, 2),
            OverrideBold2: format?.StyleFlag(secondary: true, chorus, 1),
            OverrideItalic2: format?.StyleFlag(secondary: true, chorus, 2),
            OverrideUnderline1: format?.StyleFlag(secondary: false, chorus, 4),
            OverrideUnderline2: format?.StyleFlag(secondary: true, chorus, 4),
            // 현재 절이 후렴인지 — 강조 후렴만 효과가 켜졌을 때 출력 렌더가 이 절에 강조를 적용할지 판단한다.
            CurrentPageIsChorus: chorus,
            CurrentSectionLabel: ComputeCurrentSectionLabel(item),
            // 항목 식별자 — 출력 VM 의 "항목 전환 vs 슬라이드 전환" 판별 근거(같은 곡 안 절 이동은 같은 Id 로 재송출됨).
            MessageAlert: previous.MessageAlert,
            ParentalAlert: previous.ParentalAlert,
            // (a first transition choice switches the own format on; without a look of its own the screen stays the same, a127)
            ItemDisplay: item.UseIndividualFormatting && Library.ItemDisplayFormat.Read(item.FormatData) is { } look && look != Library.ItemDisplayFormat.Empty ? look : null,
            CurrentItemId: item.Id,
            IsExternalTextPage: LiveItemKindMatcher.IsExternalTextFileItem(item),
            OverrideVerticalAlignment: format?.VerticalAlignment,
            OverrideBodyLeftMargin: format?.BodyLeftMargin,
            OverrideBodyRightMargin: format?.BodyRightMargin,
            OverrideBodyBottomMargin: format?.BodyBottomMargin,
            SongLayout: item.SongLayout,
            PptPath: LiveItemKindMatcher.IsPowerPoint(item.Kind) ? item.ContentPath : null,
            PptSlideNumber: LiveItemKindMatcher.IsPowerPoint(item.Kind) ? Math.Max(1, item.SlideNumber) : 0)
        {
            StageRegion1 = stage1, StageRegion2 = stage2,
            NotationLines = item.ShowNotations ? stage1?.ChordLines ?? [] : [],
            NotationLines2 = item.ShowNotations ? stage2?.ChordLines ?? [] : [],
            BodyFontScale = item.ProjectedFontScale,
            ItemTransitionName = ownTransitions ? format?.ItemTransitionName : null,
            SlideTransitionName = ownTransitions ? format?.SlideTransitionName : null,
            // Region 1 of a two-language song is cut into screens by measurement only with Auto Text Overflow on
            // (MainViewModel.GetSongPages); without it, a region too high for its room is drawn smaller, not clipped.
            // a066: a page cut by measurement too: GDI+ may have found room that WPF's wrapping needs a line more for.
            ShrinkBody = twoLanguageSong || item.IsMeasuredPage,
            // Region 2 is not measured when the screens are cut (gfLyrics.BuildSlidesReg2); FrmLaunchShow reduces
            // its font until it fits its room (Gf.GetOneRegionHeight).
            ShrinkBody2 = twoLanguageSong || (LiveItemKindMatcher.IsBible(item.Kind)
                && item.ProjectedTextPage?.Contains(Data.SongPageLayout.Region2Break, StringComparison.Ordinal) == true),
        };
    }

    internal static int[] FindNotationLines(string displayed, string lyricsOnly)
    {
        if (displayed == lyricsOnly) return [];
        var lines = displayed.ReplaceLineEndings("\n").Split('\n');
        var lyrics = lyricsOnly.ReplaceLineEndings("\n").Split('\n');
        List<int> notes = [];
        // Chords precede their lyric line, including when both have identical text.
        for (int i = lines.Length - 1, j = lyrics.Length - 1; i >= 0; i--)
        {
            if (j >= 0 && lines[i] == lyrics[j]) j--;
            else notes.Add(i);
        }
        notes.Reverse();
        return [.. notes];
    }

    // 곡별 배경 이미지 경로 정리 — 공백뿐이거나 비었으면 null(색 배경 유지). 앞뒤 공백 제거.
    private static string? NormalizeImagePath(string? imagePath)
        => string.IsNullOrWhiteSpace(imagePath) ? null : imagePath.Trim();

    // 곡별 폰트명 정리 — 공백뿐이거나 비었으면 null(운영/테마 기본 글꼴 상속). 앞뒤 공백 제거.
    private static string? NormalizeFontName(string? fontName)
        => string.IsNullOrWhiteSpace(fontName) ? null : fontName.Trim();

    // 레거시 폰트 크기(pt, WinForms 기본 단위)를 WPF px(DIP, 1/96")로 변환한다.
    // 1pt = 1/72", 1px(DIP) = 1/96" → px = pt × 96/72. 없으면 null(기본 크기 유지).
    // 디코더가 이미 6~100pt 로 검증하므로 변환 결과는 8~133px 범위 — 그래도 방어적으로 클램프.
    internal static int? LegacyPointToPixel(int? legacyPoint)
    {
        if (legacyPoint is not int pt)
        {
            return null;
        }

        var px = (int)Math.Round(pt * 96.0 / 72.0, MidpointRounding.AwayFromZero);
        return Math.Clamp(px, 8, 240);
    }

    // 현재 절의 Region1(주 언어) 본문. 단일 영역 곡은 기존 경로(Sequence 적용 GetVersePage)를 그대로 써 비트 동일(무회귀).
    // 이중 언어 곡은 영역-인식 GetRegionPage 의 Region1. 곡이 아니면 빈 문자열.
    // 주의: 이중 언어 경로는 현재 Sequence 를 무시하고 선형 GetRegionPages 를 쓴다(count·body 동일 소스로 정렬 보장).
    //       이중 언어 + Sequence 동시 지원·절 라벨 점프는 차기 슬라이스.
    private static string ComputeBodyText(LiveQueueItem item)
    {
        if (LiveItemKindMatcher.IsSong(item.Kind) && item.ProjectedTextPage is { } slide)
            return LyricsDisplayFormatter.FormatSongSlide(Data.SongPageLayout.SplitRegions(slide).Region1, item.ShowNotations, item.TransposeSemitones);
        if (LiveItemKindMatcher.IsExternalTextFileItem(item))
        {
            return item.ProjectedTextPage ?? TextOrTitle(
                LyricsDisplayFormatter.GetVersePage(LyricsDisplayFormatter.EmptyBlankLines(item.Lyrics), item.LyricsPageIndex, item.Sequence),
                item.TitleAsWords);
        }

        // 공지(InfoScreen)는 자유 텍스트라 가사 작성 마커([광고]·»·빈줄 등)를 해석하면 안 된다 —
        // 가사 포맷터를 건너뛰고 입력 그대로 본문으로 송출한다(마커 손상·빈 화면 false-positive 방지).
        if (LiveItemKindMatcher.IsNotice(item.Kind))
        {
            // A notice row's screen (MainViewModel.ProjectLyricsPage pages it as FrmMain does); a notice sent at once is whole.
            return item.ProjectedTextPage ?? TextOrTitle(item.Lyrics, item.TitleAsWords);
        }

        // 성경 본문은 가사 코드 마커(») 규약을 쓰지 않는다 — 코드 전처리(ExpandNotations)를 건너뛰고,
        // 일부 번역의 인용부호 »…« 가 코드 마커로 오인돼 잘리지 않게 보호한 채 절만 나눈다.
        if (LiveItemKindMatcher.IsBible(item.Kind))
        {
            // A passage flows over the slides (MainViewModel.GetSongPages): the projected page is the slide's text,
            // for both versions when there are two. Without one (no page layout) the page is a verse.
            return TextOrTitle(item.ProjectedTextPage is { } page
                ? Data.SongPageLayout.SplitRegions(page).Region1
                : ComputeBibleBody(item.Lyrics, item.LyricsPageIndex, region2: false), item.TitleAsWords);
        }

        // "코드 표시" on 이면 가사 위에 코드 줄을 끼운 전처리 가사를, off 면 원시 가사 그대로(무회귀)를 쓴다.
        var lyrics = LyricsDisplayFormatter.ExpandNotations(item.LyricsWithChords, item.ShowNotations, item.TransposeSemitones);
        return LyricsDisplayFormatter.HasRegion2(lyrics)
            ? LyricsDisplayFormatter.GetRegionPage(lyrics, item.LyricsPageIndex, item.Sequence).Region1
            : LyricsDisplayFormatter.GetVersePage(lyrics, item.LyricsPageIndex, item.Sequence);
    }

    // 성경 한 절(페이지) 본문을 안전하게 추출한다. 성경은 코드 마커(») 규약을 안 쓰므로 코드 전처리를 건너뛰고,
    // 절 분할(StripInlineNotation 포함) 동안만 '»'를 사적 영역 문자로 보호했다가 결과에서 되돌린다 — 번역 인용부호 보존.
    // region2=true 면 이중 언어 본문의 보조 언어 절을, false 면 주 언어 절을 돌려준다.
    private static string ComputeBibleBody(string? body, int pageIndex, bool region2)
    {
        if (string.IsNullOrEmpty(body))
        {
            return string.Empty;
        }

        // 먼저 정규화(줄바꿈·"Â»"→"»" 모지바케 정리)한 뒤 '»'를 보호한다 — 보호를 먼저 하면 모지바케 정리가
        // '»'를 못 찾아 'Â' 가 본문에 남는다(정규화 → 보호 순서라야 송출 본문이 깨끗).
        var guarded = LyricsDisplayFormatter.GuardLiteralNotation(LyricsDisplayFormatter.NormalizeText(body));
        string page;
        if (LyricsDisplayFormatter.HasRegion2(guarded))
        {
            var regionPage = LyricsDisplayFormatter.GetRegionPage(guarded, pageIndex);
            page = region2 ? regionPage.Region2 : regionPage.Region1;
        }
        else
        {
            page = region2 ? string.Empty : LyricsDisplayFormatter.GetVersePage(guarded, pageIndex);
        }

        return LyricsDisplayFormatter.UnguardLiteralNotation(page);
    }

    // 현재 절의 Region2(보조 언어) 본문 — 이중 언어 곡일 때만. 단일 영역·비곡은 빈 문자열.
    // Region1 과 동일 인덱스·Sequence(GetRegionPage)라 두 영역이 같은 절로 짝지어진다.
    private static string ComputeBodyText2(LiveQueueItem item)
    {
        if (LiveItemKindMatcher.IsNotice(item.Kind) || LiveItemKindMatcher.IsExternalTextFileItem(item))
        {
            return string.Empty;
        }

        // 성경은 코드 전처리를 건너뛰고 보조 언어(Region2) 절을 인용부호 보호한 채 추출(주 언어 경로와 대칭).
        if (LiveItemKindMatcher.IsBible(item.Kind))
        {
            return item.ProjectedTextPage is { } page
                ? Data.SongPageLayout.SplitRegions(page).Region2
                : ComputeBibleBody(item.Lyrics, item.LyricsPageIndex, region2: true);
        }

        // A page cut by measurement holds both regions (SongPageLayout.Paginate).
        if (LiveItemKindMatcher.IsSong(item.Kind) && item.ProjectedTextPage is { } slide)
            return LyricsDisplayFormatter.FormatSongSlide(Data.SongPageLayout.SplitRegions(slide).Region2, item.ShowNotations, item.TransposeSemitones);

        var lyrics = LyricsDisplayFormatter.ExpandNotations(item.LyricsWithChords, item.ShowNotations, item.TransposeSemitones);
        return LyricsDisplayFormatter.HasRegion2(lyrics)
            ? LyricsDisplayFormatter.GetRegionPage(lyrics, item.LyricsPageIndex, item.Sequence).Region2
            : string.Empty;
    }

    // 현재 송출 절의 섹션 라벨(예: "1절", "후렴")을 안전하게 구한다. 곡이 아니거나 가사·라벨이 없으면 빈 문자열.
    // 절 라벨은 MainViewModel 의 절 라벨 계산과 같은 포맷터 경로(단일=GetSectionLabels, 이중 언어=GetRegionSectionLabels)를 쓴다.
    // 후렴 판정("강조 후렴만")과 절 헤딩 표시가 같은 라벨을 보도록 한 곳에서 계산한다(중복·불일치 방지).
    // 참고: 성경은 절 라벨이 없어 라벨이 항상 빈 문자열 → CurrentPageIsChorus 도 늘 false. 그래서 "강조 후렴만"이 켜지면
    //       성경 항목별 강조(굵게/기울임/밑줄)는 화면에서 억제된다(성경엔 후렴 개념이 없으니 자연스러운 동작 — 색·정렬·글꼴은 무관하게 적용).
    private static string ComputeCurrentSectionLabel(LiveQueueItem item)
    {
        if (item.ProjectedSectionLabel is { } label) return label;
        if (!LiveItemKindMatcher.IsSong(item.Kind) || string.IsNullOrEmpty(item.Lyrics))
        {
            return string.Empty;
        }

        IReadOnlyList<string> labels;
        if (LyricsDisplayFormatter.HasRegion2(item.Lyrics))
        {
            // 이중 언어 라벨(GetRegionSectionLabels)은 라벨 없는 머리말 절을 빠뜨려 페이지와 어긋날 수 있다.
            // 페이지 수와 1:1 정렬될 때만 신뢰한다(어긋나면 빈 문자열 — 엉뚱한 절 라벨 표시 방지).
            // MainViewModel.RefreshLyricsPages 의 절 점프 바 가드와 동일 규칙.
            var regionLabels = LyricsDisplayFormatter.GetRegionSectionLabels(item.Lyrics, item.Sequence);
            var pageCount = LyricsDisplayFormatter.GetRegionPages(item.Lyrics, item.Sequence).Count;
            labels = regionLabels.Count == pageCount ? regionLabels : System.Array.Empty<string>();
        }
        else
        {
            // 단일 영역 라벨은 ToVersePages 와 1:1 정렬이 보장된다(라벨 없는 절은 빈 문자열).
            labels = LyricsDisplayFormatter.GetSectionLabels(item.Lyrics, item.Sequence);
        }

        var index = item.LyricsPageIndex;
        return index >= 0 && index < labels.Count ? labels[index] : string.Empty;
    }

    // 현재 송출 절이 후렴인지 — "강조 후렴만"(ChorusOnly) 효과 판정용. 위 섹션 라벨 계산을 재사용한다.
    private static bool ComputeCurrentPageIsChorus(LiveQueueItem item)
        => LyricsDisplayFormatter.IsChorusLabel(ComputeCurrentSectionLabel(item));

    // 레거시 FormatData 정렬값(1~3) → WPF 가사 정렬 enum. 없거나 범위 밖이면 null(운영 기본 정렬 유지).
    private static LyricsTextAlignment? MapAlignment(int? legacyAlign)
        => legacyAlign switch
        {
            1 => LyricsTextAlignment.Left,   // Near
            2 => LyricsTextAlignment.Center,
            3 => LyricsTextAlignment.Right,  // Far
            _ => null,
        };

    // PreviewSource가 BitmapSource이면 픽셀 단위 크기를 추출해 OutputRenderer가 ContentPlacement를
    // 정확히 계산하도록 한다. DrawingImage 등 BitmapSource가 아닌 ImageSource는 0으로 두고,
    // OutputRenderer는 0인 경우 뷰포트 전체를 사용한다.
    private static (int Width, int Height) ExtractPixelDimensions(ImageSource? source)
    {
        if (source is BitmapSource bitmap)
        {
            return (bitmap.PixelWidth, bitmap.PixelHeight);
        }
        return (0, 0);
    }

    public void HideOutput(bool blackout)
    {
        if (Current.State == LiveState.Off)
        {
            return;
        }

        Update(Current with
        {
            State = LiveState.Hidden,
            IsBlackout = blackout,
            // Black/Hide 는 Clear 와 상호 배타 — 전환 시 비우기 플래그를 끈다.
            IsCleared = false,
            IsReferenceAlertVisible = false,
            ReferenceAlertText = string.Empty,
            LyricsAlertMessage = string.Empty,
        });
    }

    private static string TextOrTitle(string? text, string title)
        => string.IsNullOrWhiteSpace(text) ? title : text;

    // 화면 비우기(레거시 LiveClear) — 콘텐츠는 감추되 배경은 유지(완전 검정인 Black 과 구별).
    // State=Hidden + IsCleared=true 로 두어 출력 렌더러가 Cleared 씬(배경만)으로 해석한다.
    // 콘텐츠(가사·슬라이드 등)는 보존하므로 Restore 시 직전 항목이 그대로 다시 보인다.
    public void ClearOutput()
    {
        if (Current.State == LiveState.Off)
        {
            return;
        }

        Update(Current with
        {
            State = LiveState.Hidden,
            IsBlackout = false,
            IsCleared = true,
            IsReferenceAlertVisible = false,
            ReferenceAlertText = string.Empty,
            LyricsAlertMessage = string.Empty,
        });
    }

    public void SetBlackout(bool on)
        => SetSwitches(on, Current.State == LiveState.Hidden && Current.IsCleared);

    public void SetCleared(bool on)
        => SetSwitches(Current.State == LiveState.Hidden && Current.IsBlackout, on);

    // Both switches may be on: the renderer shows black first (OutputRenderer.GetSceneKind), so turning Black off
    // returns to the cleared screen. With both off the output is back.
    private void SetSwitches(bool black, bool cleared)
    {
        if (Current.State == LiveState.Off)
        {
            return;
        }

        if (!black && !cleared)
        {
            Restore();
            return;
        }

        Update(Current with
        {
            State = LiveState.Hidden,
            IsBlackout = black,
            IsCleared = cleared,
            IsReferenceAlertVisible = false,
            ReferenceAlertText = string.Empty,
            LyricsAlertMessage = string.Empty,
        });
    }

    // 숨김/블랙아웃/비우기에서 송출 화면을 되살린다 — 콘텐츠(가사·슬라이드)는 보존되므로
    // 상태만 Active 로 되돌리고 블랙아웃·비우기 플래그를 해제하면 직전 항목이 그대로 다시 보인다.
    public void Restore()
    {
        if (Current.State != LiveState.Hidden)
        {
            return;
        }

        Update(Current with
        {
            State = LiveState.Active,
            IsBlackout = false,
            IsCleared = false,
        });
    }

    // 출력 강제 재렌더(레거시 RefreshOutput) — 스냅샷이 바뀌지 않아도 현재 상태로 SessionChanged 를
    // 다시 발생시켜 출력 창이 씬을 다시 그리게 한다(디스플레이 글리치·설정 변경 후 복구용).
    // Update 의 동등성 가드를 우회해야 하므로 이벤트를 직접 발생시킨다.
    public void Refresh()
        => SessionChanged?.Invoke(this, new LiveSessionChangedEventArgs(Current));

    public void SetLyricsAlertMessage(string text)
    {
        if (Current.State == LiveState.Off)
        {
            return;
        }

        Update(Current with
        {
            LyricsAlertMessage = NormalizeLyricsAlertMessage(text),
        });
    }

    public void SetAudienceAlert(bool parental, OutputAlert? alert)
    {
        if (Current.State != LiveState.Active && alert is not null) return;
        Update(parental ? Current with { ParentalAlert = alert } : Current with { MessageAlert = alert });
    }

    public void SetReferenceAlert(bool visible, string text)
    {
        if (Current.State != LiveState.Active)
        {
            return;
        }

        Update(Current with
        {
            IsReferenceAlertVisible = visible,
            ReferenceAlertText = visible ? NormalizeReferenceAlertText(text) : string.Empty,
        });
    }

    public void Stop() => Update(LiveSessionSnapshot.Off);

    private void Update(LiveSessionSnapshot snapshot)
    {
        if (snapshot == Current)
        {
            return;
        }

        Current = snapshot;
        SessionChanged?.Invoke(this, new LiveSessionChangedEventArgs(snapshot));
    }

    private static string NormalizeReferenceAlertText(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return " ";
        }

        return trimmed.Length <= 50 ? trimmed : trimmed[..50];
    }

    private static string NormalizeLyricsAlertMessage(string text)
        => text.Trim();
}
