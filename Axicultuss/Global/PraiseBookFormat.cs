using System.Text;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// How a praise book or worship list document is laid out (Gf.PraiseBookFormat), kept in the list header with the list's
/// default format: the text styles of its parts and the values 151 to 180, read by Read and written by AppendTo.
/// </summary>
internal sealed class PraiseBookFormat
{
	public readonly PraiseBookTextStyle[] TextStyles = new PraiseBookTextStyle[PraiseBookTextStyle.PartCount];
	public readonly int[] ShowHeadings = new int[4];
	public int LyricsPattern;
	public int ShowSection;
	public int ShowColumns;
	public int PageSize;
	public readonly int[] Spacing = new int[2];
	public int ShowScreenBreaks;
	public int OneSongPerPage;
	public SortBy CJKGroupStyle = SortBy.Alpha;
	public int ShowNotations;
	public int ShowTiming;
	public int ShowKey;
	public int ShowCapo;
	public int CapoZero;

	/// <summary>Reads the list header's document layout; a value missing or out of range gets its default.</summary>
	public void Read(string[] header)
	{
		int Numeric(int index) => Gf.ExtractNumericData(header[index]);
		int headerValue;

		PraiseBookTextStyle.ReadHeader(header, TextStyles, Gf.BlackScreenColour);
		ShowHeadings[0] = 1;
		ShowHeadings[1] = 1;
		ShowHeadings[2] = 0;
		ShowHeadings[3] = 0;
		LyricsPattern = 1;
		ShowSection = 2;
		ShowColumns = 2;
		PageSize = 0;
		Spacing[0] = 0;
		Spacing[1] = 2;
		ShowScreenBreaks = 1;
		OneSongPerPage = 0;
		CJKGroupStyle = SortBy.Alpha;
		headerValue = Numeric(151);
		ShowHeadings[0] = DataUtil.GetBitValue(headerValue, 1);
		ShowHeadings[1] = DataUtil.GetBitValue(headerValue, 2);
		ShowHeadings[2] = DataUtil.GetBitValue(headerValue, 3);
		ShowHeadings[3] = DataUtil.GetBitValue(headerValue, 4);
		headerValue = Numeric(153);
		LyricsPattern = ((headerValue is < 0 or > 1) ? 1 : headerValue);
		headerValue = Numeric(154);
		ShowSection = ((headerValue is < 0 or > 2) ? 2 : headerValue);
		headerValue = Numeric(155);
		ShowColumns = ((headerValue is < 1 or > 2) ? 2 : headerValue);
		headerValue = Numeric(156);
		PageSize = ((headerValue is not (< 0 or > 1)) ? headerValue : 0);
		headerValue = Numeric(170);
		Spacing[0] = ((headerValue is not (< 0 or > 5)) ? headerValue : 0);
		headerValue = Numeric(171);
		Spacing[1] = ((headerValue is < 1 or > 20) ? 2 : headerValue);
		headerValue = Numeric(172);
		ShowScreenBreaks = ((headerValue is < 0 or > 1) ? 1 : headerValue);
		headerValue = Numeric(173);
		OneSongPerPage = ((headerValue is not (< 0 or > 1)) ? headerValue : 0);
		headerValue = Numeric(174);
		CJKGroupStyle = (SortBy)((headerValue is not (< 0 or > 1)) ? headerValue : 0);
		headerValue = Numeric(180);
		ShowNotations = DataUtil.GetBitValue(headerValue, 1);
		ShowTiming = DataUtil.GetBitValue(headerValue, 2);
		ShowKey = DataUtil.GetBitValue(headerValue, 3);
		ShowCapo = DataUtil.GetBitValue(headerValue, 4);
		CapoZero = ((headerValue >= 0) ? DataUtil.GetBitValue(headerValue, 5) : 0);
	}

	public void AppendTo(StringBuilder builder)
	{
		for (int part = 0; part < TextStyles.Length; part++)
		{
			TextStyles[part].AppendToHeader(builder, part);
		}
		builder.AppendFormat("{0}={1}>", 151, ShowHeadings[0] + ShowHeadings[1] * 2 + ShowHeadings[2] * 4 + ShowHeadings[3] * 8);
		builder.AppendFormat("{0}={1}>", 153, LyricsPattern);
		builder.AppendFormat("{0}={1}>", 154, ShowSection);
		builder.AppendFormat("{0}={1}>", 155, ShowColumns);
		builder.AppendFormat("{0}={1}>", 156, PageSize);
		builder.AppendFormat("{0}={1}>", 170, Spacing[0]);
		builder.AppendFormat("{0}={1}>", 171, Spacing[1]);
		builder.AppendFormat("{0}={1}>", 172, ShowScreenBreaks);
		builder.AppendFormat("{0}={1}>", 173, OneSongPerPage);
		builder.AppendFormat("{0}={1}>", 174, CJKGroupStyle);
		builder.AppendFormat("{0}={1}>", 180, ShowNotations + ShowTiming * 2 + ShowKey * 4 + ShowCapo * 8 + CapoZero * 16);
	}
}
