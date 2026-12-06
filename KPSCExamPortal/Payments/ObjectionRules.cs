using System;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using KPSCExamPortal.DLL;

namespace KPSCExamPortal.Payments
{
    /// <summary>Which window: each examination has one for each kind.</summary>
    public enum ObjectionKind
    {
        /// <summary>Answer key objections: dbo.Exam.ObjectionStart / ObjectionEnd.</summary>
        KeyAnswer,

        /// <summary>Marks objections: dbo.Exam.MarksObjectionStart / MarksObjectionEnd.</summary>
        Marks
    }

    /// <summary>The period during which objections may be filed for an examination.</summary>
    public class ObjectionWindow
    {
        public ObjectionKind Kind;
        public DateTime? Start;
        public DateTime? End;
        public bool IsOpen;

        /// <summary>The window has a start, and it has not come yet (by the database clock, as IsOpen).</summary>
        public bool NotStarted;

        private const string DateFormat = "dd-MMM-yyyy hh:mm tt";

        /// <summary>
        /// Last date to file, for the scrolling notice on the candidate's objection
        /// pages while the window is open; empty when the window has no end.
        /// </summary>
        public string LastDateMessage
        {
            get
            {
                if (!End.HasValue)
                    return "";

                return (Kind == ObjectionKind.Marks
                        ? "Last date to submit marks objections: "
                        : "Last date to submit objections: ")
                    + End.Value.ToString(DateFormat, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Message for candidates when the window is not open.</summary>
        public string ClosedMessage
        {
            get
            {
                if (NotStarted)
                {
                    return Kind == ObjectionKind.Marks
                        ? "Marks objections have not started yet."
                        : "Answer key objections have not started yet.";
                }

                if (End.HasValue)
                {
                    return "The objection window closed on "
                        + End.Value.ToString(DateFormat, CultureInfo.InvariantCulture) + ".";
                }

                return "Objections are not open for this examination.";
            }
        }
    }

    public static class ObjectionRules
    {
        /// <summary>Fee per objection in rupees, from the ObjectionFee app setting.</summary>
        public static decimal Fee
        {
            get
            {
                decimal fee;

                if (!decimal.TryParse(ConfigurationManager.AppSettings["ObjectionFee"],
                        NumberStyles.Number, CultureInfo.InvariantCulture, out fee) || fee <= 0)
                {
                    throw new ConfigurationErrorsException("App setting 'ObjectionFee' is not set.");
                }

                return fee;
            }
        }

        /// <summary>
        /// SQL that shows a stored answer key objection answer as the candidate
        /// chose it. dbo.Objections.ObjectionAnswer keeps the codes 1 to 5,
        /// comma-separated, and 5 is "Grace" on the form, so "5" reads "Grace"
        /// and "1,5" reads "1,Grace". <paramref name="column"/> is a column name
        /// from the calling query, never input.
        /// </summary>
        public static string AnswerTextSql(string column)
        {
            return "REPLACE(" + column + ", '5', 'Grace')";
        }

        /// <summary>
        /// The examination as dbo.Exam describes it, for the header stamped on
        /// supporting documents; its code when it has no description. "|"
        /// separates the header's items (PdfHeaderStamper wraps at it), so one
        /// in the name is printed as "/".
        /// </summary>
        public static string ExamNameForHeader(string examCode)
        {
            object description = new SqlHelper().ExecuteScalar(
                "SELECT ExamDescription FROM dbo.Exam WHERE ExamCode = @ExamCode",
                new SqlParameter("@ExamCode", SqlDbType.VarChar, 5) { Value = examCode ?? "" });

            string name = description == null || description == DBNull.Value
                ? ""
                : Convert.ToString(description).Trim();

            return (name.Length > 0 ? name : examCode ?? "").Replace('|', '/');
        }

        /// <summary>The dbo.Exam columns holding the start and end of a kind's window.</summary>
        public static string StartColumn(ObjectionKind kind)
        {
            return kind == ObjectionKind.Marks ? "MarksObjectionStart" : "ObjectionStart";
        }

        public static string EndColumn(ObjectionKind kind)
        {
            return kind == ObjectionKind.Marks ? "MarksObjectionEnd" : "ObjectionEnd";
        }

        /// <summary>
        /// Window dates live in dbo.Exam: ObjectionStart / ObjectionEnd for answer
        /// key objections, MarksObjectionStart / MarksObjectionEnd for marks
        /// objections. The database clock decides whether it is open; an empty
        /// start or end means no limit.
        /// </summary>
        public static ObjectionWindow GetWindow(string examCode, ObjectionKind kind)
        {
            // Column names come from StartColumn / EndColumn only, never from input.
            string start = StartColumn(kind), end = EndColumn(kind);

            DataTable dt = new SqlHelper().ExecuteDataTable(
                "SELECT " + start + " AS ObjectionStart, " + end + " AS ObjectionEnd, " +
                "CASE WHEN (" + start + " IS NULL OR " + start + " <= GETDATE()) " +
                "AND (" + end + " IS NULL OR " + end + " >= GETDATE()) THEN 1 ELSE 0 END AS IsOpen, " +
                "CASE WHEN " + start + " > GETDATE() THEN 1 ELSE 0 END AS NotStarted " +
                "FROM dbo.Exam WHERE ExamCode = @ExamCode AND IsActive = 'Y'",
                new SqlParameter("@ExamCode", SqlDbType.VarChar, 5) { Value = examCode ?? "" });

            ObjectionWindow window = new ObjectionWindow { Kind = kind };

            if (dt.Rows.Count == 0)
                return window;

            DataRow row = dt.Rows[0];

            window.Start = row["ObjectionStart"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["ObjectionStart"]);
            window.End = row["ObjectionEnd"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["ObjectionEnd"]);
            window.IsOpen = Convert.ToInt32(row["IsOpen"]) == 1;
            window.NotStarted = Convert.ToInt32(row["NotStarted"]) == 1;

            return window;
        }
    }
}
