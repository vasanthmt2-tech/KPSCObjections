using System;
using System.Configuration;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace KPSCExamPortal.Results
{
    /// <summary>
    /// The final key and how each question is marked. The key answer rules
    /// (Normalize, FromExcelCell) are also those of the provisional key for
    /// answer key objections.
    ///
    /// A key answer is one option 1 to 4, several accepted options such as
    /// "3/4", or "GRACE" (every candidate gets the marks). A candidate's
    /// marked answer is 1 to 4, 5 (the "not attempting" circle), empty (left
    /// blank: nothing shaded) or anything else the scanner reported (for
    /// example two circles shaded).
    ///
    ///   GRACE                       the correct-answer marks, for everyone
    ///   5th circle                   0
    ///   left blank                  the left-blank marks
    ///   one of the accepted answers the correct-answer marks
    ///   anything else               the wrong-answer marks
    ///
    /// The marks are set per paper in Web.config (see <see cref="MarkScheme"/>).
    /// </summary>
    public static class OmrKey
    {
        public const string Grace = "GRACE";
        public const string NotAttempted = "5";

        private static readonly Regex OptionList = new Regex(@"^[1-4](/[1-4])*$");

        // Words and signs that join several accepted answers: "2 or 3",
        // "2 and 3", "2 & 3", "2,3", "2/3".
        private static readonly Regex Joiner = new Regex(@"\s*(OR|AND|&|,|/)\s*");

        /// <summary>
        /// The key answer in its stored form ("2", "3/4", "GRACE"), or null
        /// when it is not a valid key answer. Several accepted answers may be
        /// written "2 or 3", "2 and 3", "2 & 3", "2,3" or "2/3", in any case and
        /// with any spaces; all become "2/3". "grace" becomes "GRACE".
        /// </summary>
        public static string Normalize(string keyAnswer)
        {
            string value = Joiner.Replace((keyAnswer ?? "").Trim().ToUpperInvariant(), "/").Replace(" ", "");

            if (value == Grace)
                return Grace;

            if (!OptionList.IsMatch(value))
                return null;

            // Each option once, in order: "4/3/4" becomes "3/4".
            return string.Join("/", value.Split('/').Distinct().OrderBy(v => v, StringComparer.Ordinal));
        }

        /// <summary>
        /// The Key Answer cell of an uploaded key file, as the admin typed it.
        /// Excel turns a typed 1/2 into a date (1 February, or 2 January on a
        /// PC with month-first dates) and 1/2/3 into 1 February 2003: the day
        /// and month, and the year's last digit for 2001 to 2004, are the
        /// answers, so such a date gives back "1/2" or "1/2/3" whatever the
        /// PC's date order. Any other cell gives its text as shown in Excel.
        /// </summary>
        public static string FromExcelCell(IXLCell cell)
        {
            if (cell.DataType != XLDataType.DateTime)
                return cell.GetFormattedString().Trim();

            DateTime date = cell.GetDateTime();

            string answers = date.Day + "/" + date.Month;

            if (date.Year >= 2001 && date.Year <= 2004)
                answers += "/" + (date.Year - 2000);

            return answers;
        }

        /// <summary>
        /// Marks for one question, or null for the 5th circle (shown as an
        /// empty cell, as no marks are given or taken).
        /// </summary>
        public static decimal? Marks(string markedAnswer, string keyAnswer, MarkScheme scheme)
        {
            string key = (keyAnswer ?? "").Trim().ToUpperInvariant();
            string marked = (markedAnswer ?? "").Trim();

            if (key == Grace)
                return scheme.Correct;

            if (marked == NotAttempted)
                return null;

            if (marked.Length == 0)
                return scheme.LeftBlank;

            return key.Split('/').Contains(marked) ? scheme.Correct : scheme.Wrong;
        }

        /// <summary>"1.5", "-0.375", "0" or "" for the result page.</summary>
        public static string Format(decimal? marks)
        {
            return marks.HasValue ? marks.Value.ToString("0.###", CultureInfo.InvariantCulture) : "";
        }
    }

    /// <summary>
    /// The marks for one question of a paper: correct answer, wrong answer and
    /// left blank. Web.config sets them as "correct;wrong;left blank", for
    /// example <c>Marks.P1 = "1.5;0;-0.375"</c>; <c>Marks.&lt;ExamCode&gt;.P1</c>
    /// sets them for one examination only. A paper with no setting uses
    /// +2, -0.5, -0.5.
    /// </summary>
    public sealed class MarkScheme
    {
        public decimal Correct { get; private set; }
        public decimal Wrong { get; private set; }
        public decimal LeftBlank { get; private set; }

        public static MarkScheme For(string examCode, string paper)
        {
            string value = ConfigurationManager.AppSettings["Marks." + examCode + "." + paper] ??
                           ConfigurationManager.AppSettings["Marks." + paper];

            MarkScheme scheme = Parse(value);

            if (scheme == null && value != null)
                throw new ConfigurationErrorsException(
                    "Web.config: the Marks setting for " + paper + " must be \"correct;wrong;left blank\", for example \"1.5;0;-0.375\".");

            return scheme ?? new MarkScheme { Correct = 2m, Wrong = -0.5m, LeftBlank = -0.5m };
        }

        private static MarkScheme Parse(string value)
        {
            if (value == null)
                return null;

            string[] parts = value.Split(';');
            decimal[] marks = new decimal[3];

            if (parts.Length != 3)
                return null;

            for (int i = 0; i < 3; i++)
                if (!decimal.TryParse(parts[i].Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out marks[i]))
                    return null;

            return new MarkScheme { Correct = marks[0], Wrong = marks[1], LeftBlank = marks[2] };
        }

        /// <summary>The rule in words, for under the result popup.</summary>
        public string Describe()
        {
            return "Marks: correct answer " + Signed(Correct) +
                   ", wrong answer " + Signed(Wrong) +
                   ", question left blank " + Signed(LeftBlank) +
                   ", not attempted (5th circle) 0. GRACE: " + Signed(Correct) + " for every candidate.";
        }

        private static string Signed(decimal marks)
        {
            return (marks > 0 ? "+" : "") + OmrKey.Format(marks);
        }
    }
}
