using System.Text;

namespace KPSCExamPortal.Security
{
    /// <summary>
    /// Question paper versions ("sets") and where their question numbers are
    /// kept in dbo.KeyAnswers.
    ///
    /// Paper P1 has sets A to L and paper P2 has sets M to X. Each paper has
    /// 12 sets, so dbo.KeyAnswers keeps 12 columns, Set1 to Set12, by
    /// position: for P1 the column Set1 holds set A, and for P2 it holds set
    /// M (Set2 holds B or N, and so on up to Set12 holding L or X).
    /// Database\migrations\005_KeyAnswerSetNumbers.sql renamed them from
    /// SetA..SetL.
    ///
    /// An examination may instead have only 4 sets: A to D for P1 and P to S
    /// for P2. They are kept in the column of their letter all the same (A to
    /// D in Set1 to Set4, P to S in Set4 to Set7), so every query that maps a
    /// version to its column works for both; the other columns stay empty.
    /// </summary>
    public static class KeySets
    {
        public const int Count = 12;

        private static readonly string[] Columns =
        {
            "Set1", "Set2", "Set3", "Set4", "Set5", "Set6",
            "Set7", "Set8", "Set9", "Set10", "Set11", "Set12"
        };

        private static bool IsP2(string paperCode)
        {
            return string.Equals((paperCode ?? "").Trim(), "P2", System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The first set letter of a paper: A for P1, M for P2.</summary>
        public static char FirstLetter(string paperCode)
        {
            return IsP2(paperCode) ? 'M' : 'A';
        }

        /// <summary>The set letters of a paper, e.g. "A to L".</summary>
        public static string Range(string paperCode)
        {
            char first = FirstLetter(paperCode);
            return first + " to " + (char)(first + Count - 1);
        }

        /// <summary>
        /// The set letters of a key answer file, in column order: the paper's
        /// 12 sets, or the 4 sets of an examination that has only 4 (P1: ABCD,
        /// P2: PQRS).
        /// </summary>
        public static string Letters(string paperCode, bool fourSets)
        {
            if (fourSets)
                return IsP2(paperCode) ? "PQRS" : "ABCD";

            StringBuilder letters = new StringBuilder();

            for (int i = 0; i < Count; i++)
                letters.Append((char)(FirstLetter(paperCode) + i));

            return letters.ToString();
        }

        /// <summary>
        /// The position 0..11 of a set letter in its paper, that is the
        /// column Set1..Set12 that holds it; -1 if the paper has no such set.
        /// </summary>
        public static int Position(string paperCode, char letter)
        {
            int position = char.ToUpperInvariant(letter) - FirstLetter(paperCode);
            return position >= 0 && position < Count ? position : -1;
        }

        /// <summary>
        /// Reads the header row of a key answer file: M, Key Answer, then a
        /// Set column for each set, either the paper's 12 sets or 4 (Set A to
        /// Set D for P1, Set P to Set S for P2). A file whose 7th column has
        /// no header is read as a 4-set file. Returns the set letters in
        /// column order (the sets start in column 3), or null with the reason
        /// in <paramref name="error"/>. <paramref name="header"/> gives the
        /// text of a header cell by its column number (1-based).
        /// </summary>
        public static string FileSets(string paperCode, System.Func<int, string> header, out string error)
        {
            // A result file (S.No, RegNo, Version, ...) is easy to pick by
            // mistake here: say where it belongs instead of "Expected: M".
            if (NormalizeHeader(header(2)).Replace(".", "") == "REGNO")
            {
                error = "This is a result file (candidates' answers and marks), not a key answer file. " +
                        "Upload it in UPLOAD RESULTS.";
                return null;
            }

            bool fourSets = NormalizeHeader(header(3 + 4)).Length == 0;
            string letters = Letters(paperCode, fourSets);

            for (int col = 1; col <= 2 + letters.Length; col++)
            {
                string expected = col == 1 ? "M" : col == 2 ? "Key Answer" : "Set " + letters[col - 3];

                if (NormalizeHeader(header(col)) != NormalizeHeader(expected))
                {
                    error = "Invalid Excel header in column " + col + ". Expected: " + expected +
                            " (paper " + paperCode + " has sets " + Range(paperCode) +
                            ", or " + Letters(paperCode, true)[0] + " to " + Letters(paperCode, true)[3] +
                            " when the examination has 4 sets).";
                    return null;
                }
            }

            error = null;
            return letters;
        }

        /// <summary>"Set A" and "SETA" are the same header.</summary>
        private static string NormalizeHeader(string value)
        {
            return (value ?? "").Trim().Replace(" ", "").ToUpperInvariant();
        }

        /// <summary>True when the version code is one of the paper's set letters.</summary>
        public static bool IsValid(string paperCode, string versionCode)
        {
            if (versionCode == null || versionCode.Length != 1)
                return false;

            int position = versionCode[0] - FirstLetter(paperCode);
            return position >= 0 && position < Count;
        }

        /// <summary>
        /// SQL for a derived table that maps each version's question number to
        /// the master question, one row per (SubjectCode, VersionCode,
        /// VersionQuestionNo), with MasterQuestionNo and MasterAnswer. For
        /// joining many objections at once: an equality join on this small
        /// table is far cheaper than evaluating a CASE over the Set columns for
        /// every objection. <paramref name="examParam"/> is the SQL parameter
        /// holding the examination code, or null for every examination (the
        /// map then also has ExamCode, to join on). When a key file maps one
        /// version question number to several master questions, the lowest is
        /// used.
        /// </summary>
        public static string MasterMapSql(string examParam)
        {
            StringBuilder values = new StringBuilder();

            for (int i = 0; i < Count; i++)
            {
                if (i > 0)
                    values.Append(", ");

                values.Append("('").Append((char)('A' + i)).Append("', ka.").Append(Columns[i]).Append("), ")
                      .Append("('").Append((char)('M' + i)).Append("', ka.").Append(Columns[i]).Append(")");
            }

            return @"(
                SELECT ExamCode, SubjectCode, VersionCode, VersionQuestionNo, MasterQuestionNo, MasterAnswer
                FROM (
                    SELECT ka.ExamCode, ka.SubjectCode, v.VersionCode,
                           TRY_CONVERT(INT, LTRIM(RTRIM(v.Q))) AS VersionQuestionNo,
                           ka.QuestionNo AS MasterQuestionNo, ka.MasterAnswer,
                           ROW_NUMBER() OVER (PARTITION BY ka.ExamCode, ka.SubjectCode, v.VersionCode, TRY_CONVERT(INT, LTRIM(RTRIM(v.Q)))
                                              ORDER BY ka.QuestionNo) AS Rn
                    FROM dbo.KeyAnswers ka
                    CROSS APPLY (VALUES " + values + @") v(VersionCode, Q)
                    WHERE " + (examParam == null ? "" : "ka.ExamCode = " + examParam + " AND ") + @"v.Q IS NOT NULL
                ) x
                WHERE Rn = 1 AND VersionQuestionNo IS NOT NULL)";
        }

        /// <summary>
        /// SQL expression for the question number of a dbo.KeyAnswers row in
        /// the version given by <paramref name="versionExpr"/>: A or M reads
        /// Set1, B or N reads Set2, and so on up to L or X reading Set12.
        /// With <paramref name="asInt"/> the value is converted to INT (NULL
        /// when it is not a number).
        /// </summary>
        public static string QuestionColumnSql(string tableAlias, string versionExpr, bool asInt)
        {
            StringBuilder sql = new StringBuilder("CASE UPPER(LTRIM(RTRIM(" + versionExpr + ")))");

            for (int i = 0; i < Count; i++)
            {
                string column = tableAlias + "." + Columns[i];

                sql.Append(" WHEN '").Append((char)('A' + i)).Append("' THEN ")
                   .Append(asInt ? "TRY_CONVERT(INT, " + column + ")" : column)
                   .Append(" WHEN '").Append((char)('M' + i)).Append("' THEN ")
                   .Append(asInt ? "TRY_CONVERT(INT, " + column + ")" : column);
            }

            return sql.Append(" END").ToString();
        }
    }
}
