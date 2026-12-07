
using KPSCExamPortal.Security;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Web;
using System.Web.UI;
using System.Web.UI.WebControls;
using ClosedXML.Excel;
using KPSCExamPortal.DLL;
using KPSCExamPortal.Results;

namespace KPSCExamPortal.Admin.AnswerKey
{
    public partial class UploadKeyAnswer : KPSCExamPortal.Security.AdminPage
    {
        SqlHelper sh = new SqlHelper();

        private readonly string connectionString =
            ConfigurationManager.ConnectionStrings[
                "Objection_ConnectionString"].ConnectionString;

        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                BindExamination();
                BindUploadedDocuments();
            }
        }

        // ---------------------------------------------------------
        // BIND EXAMINATION DROPDOWN
        // ---------------------------------------------------------

        public void BindExamination()
        {
            DataTable dt = sh.ExecuteDataTable(
                "SELECT ExamCode, ExamDescription FROM dbo.Exam WHERE IsActive = 'Y' ORDER BY ExamCode");

            bindDropDownList(ddlExamCode, dt);
        }

        public void bindDropDownList(
            ListControl lstcontrol,
            DataTable dt)
        {
            lstcontrol.Items.Clear();

            lstcontrol.DataSource = dt;
            lstcontrol.DataValueField = dt.Columns[0].ToString();
            lstcontrol.DataTextField = dt.Columns[1].ToString();

            lstcontrol.DataBind();

            lstcontrol.Items.Insert(
                0, new ListItem("---SELECT---", "---SELECT---"));
        }

        /// <summary>
        /// Reloads the examination list, keeping <paramref name="examCode"/>
        /// selected while it is still active (dbo.Exam.IsActive = 'Y'). False,
        /// with a message, when it was made inactive after the page was opened:
        /// it then drops out of the lists and nothing is uploaded for it.
        /// </summary>
        private bool ExamStillActive(string examCode)
        {
            BindExamination();

            if (ddlExamCode.Items.FindByValue(examCode) != null)
            {
                ddlExamCode.SelectedValue = examCode;
                return true;
            }

            ddlSubjectCode.Items.Clear();
            ddlSubjectCode.Items.Insert(
                0, new ListItem("---SELECT---", "---SELECT---"));

            ShowMessage(
                "That examination is no longer active, so its key answers are hidden. Please select another examination.",
                false);

            BindUploadedDocuments();
            return false;
        }

        // ---------------------------------------------------------
        // BIND UPLOADED DOCUMENT GRID
        // ---------------------------------------------------------

        /// <summary>Documents of the active examinations (dbo.Exam.IsActive = 'Y') only.</summary>
        private void BindUploadedDocuments()
        {
            using (SqlConnection con =
                new SqlConnection(connectionString))
            {
                string query = @"
                    SELECT
                        d.DocumentId,
                        d.ExamCode,
                        ISNULL(e.ExamDescription, d.ExamCode) AS ExamDesc,
                        d.SubjectCode,
                        ISNULL(s.SubjectDescription, d.SubjectCode) AS SubjectDesc,
                        d.FileName,
                        d.UploadedOn
                    FROM dbo.UploadedKeyAnswerDocuments d
                    INNER JOIN dbo.Exam e ON e.ExamCode = d.ExamCode AND e.IsActive = 'Y'
                    -- d.SubjectCode holds the paper code (P1, P2); its name
                    -- (Paper I - 673) is that examination's dbo.Subject row.
                    LEFT JOIN dbo.Subject s ON s.ExamCode = d.ExamCode AND s.PaperCode = d.SubjectCode
                    ORDER BY d.UploadedOn DESC";

                using (SqlDataAdapter da =
                    new SqlDataAdapter(query, con))
                {
                    DataTable dt = new DataTable();

                    da.Fill(dt);

                    gvUploadedDocuments.DataSource = dt;
                    gvUploadedDocuments.DataBind();
                }
            }
        }

        // ---------------------------------------------------------
        // UPLOAD KEY ANSWER EXCEL FILE
        // ---------------------------------------------------------

        protected void btnUpload_Click(object sender, EventArgs e)
        {
            lblMessage.Text = "";

            string savedFilePath = null;
            bool uploadCommitted = false;

            try
            {
                // 1. Validate Examination

                if (ddlExamCode.SelectedValue == "---SELECT---")
                {
                    ShowMessage(
                        "Please select Examination.", false);
                    return;
                }

                // 2. Validate Subject Code

                if (ddlSubjectCode.SelectedValue == "---SELECT---")
                {
                    ShowMessage(
                        "Please select Subject Code.", false);
                    return;
                }

                string examCode =
                    ddlExamCode.SelectedValue.Trim();

                string subjectCode =
                    ddlSubjectCode.SelectedValue.Trim();

                // 2a. The examination must still be active: the page may
                // have been opened before it was made inactive.

                if (!ExamStillActive(examCode))
                    return;

                // 3. Validate Excel File

                if (!fuKeyAnswers.HasFile)
                {
                    ShowMessage(
                        "Please select an Excel file.", false);
                    return;
                }

                string extension =
                    Path.GetExtension(
                        fuKeyAnswers.FileName).ToLowerInvariant();

                if (extension != ".xlsx")
                {
                    ShowMessage(
                        "Only .xlsx Excel files are allowed.", false);
                    return;
                }

                if (fuKeyAnswers.PostedFile.ContentLength == 0)
                {
                    ShowMessage(
                        "The selected Excel file is empty.", false);
                    return;
                }

                if (fuKeyAnswers.PostedFile.ContentLength >
                    5 * 1024 * 1024)
                {
                    ShowMessage(
                        "Excel file size cannot exceed 5 MB.", false);
                    return;
                }

                // Read file bytes once.
                // These bytes will be used for both Excel processing
                // and saving the original document.

                byte[] excelBytes = fuKeyAnswers.FileBytes;

                // 4. Read Excel File

                List<string[]> answerRows =
                    new List<string[]>();

                // The file's set letters in column order: 12 sets, or 4.
                string setLetters = null;

                using (MemoryStream excelStream =
                    new MemoryStream(excelBytes))
                using (XLWorkbook workbook =
                    new XLWorkbook(excelStream))
                {
                    IXLWorksheet worksheet =
                        workbook.Worksheet(1);

                    // Columns: master question number, key answer and the
                    // paper's sets, all 12 (P1: Set A to Set L, P2: Set M
                    // to Set X) or 4 when the examination has only 4 (P1:
                    // Set A to Set D, P2: Set P to Set S); see
                    // Security\KeySets.cs.

                    // 5. Validate Excel Headers

                    string headerError;

                    setLetters = KeySets.FileSets(
                        subjectCode,
                        col => worksheet.Cell(1, col).GetFormattedString(),
                        out headerError);

                    if (setLetters == null)
                    {
                        ShowMessage(headerError, false);
                        return;
                    }

                    int lastColumn = 2 + setLetters.Length;

                    // 6. Read Question Rows

                    int lastRow =
                        worksheet.LastRowUsed() == null
                            ? 1
                            : worksheet.LastRowUsed().RowNumber();

                    HashSet<int> questionNumbers =
                        new HashSet<int>();

                    for (int row = 2; row <= lastRow; row++)
                    {
                        bool isEmpty = true;

                        for (int col = 1; col <= lastColumn; col++)
                        {
                            if (!worksheet.Cell(row, col).IsEmpty())
                            {
                                isEmpty = false;
                                break;
                            }
                        }

                        if (isEmpty)
                            continue;

                        string questionText =
                            worksheet.Cell(row, 1)
                                .GetFormattedString().Trim();

                        int questionNo;

                        if (!int.TryParse(
                            questionText,
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out questionNo) || questionNo <= 0)
                        {
                            ShowMessage(
                                "Invalid Question Number at Excel row " +
                                row, false);

                            return;
                        }

                        if (!questionNumbers.Add(questionNo))
                        {
                            ShowMessage(
                                "Duplicate Question Number " +
                                questionNo +
                                " found at Excel row " + row,
                                false);

                            return;
                        }

                        // M, the key answer, then each set in the place of
                        // its column Set1..Set12 (by its letter): a 4-set
                        // file leaves the other sets empty (NULL).
                        string[] values = new string[2 + KeySets.Count];

                        for (int col = 1; col <= lastColumn; col++)
                        {
                            string text =
                                worksheet.Cell(row, col)
                                    .GetFormattedString().Trim();

                            if (col > 1 && text.Length > 20)
                            {
                                ShowMessage(
                                    "Answer exceeds 20 characters at " +
                                    "Excel row " + row +
                                    ", column " + col,
                                    false);

                                return;
                            }

                            int index = col <= 2
                                ? col - 1
                                : 2 + KeySets.Position(subjectCode, setLetters[col - 3]);

                            values[index] = text;
                        }

                        // The provisional key: one answer 1 to 4, several
                        // answers such as 1,2 (or 1/2, 1 or 2), or GRACE;
                        // stored as "2", "1/2" or "GRACE", as the final key
                        // is (Results\OmrKey.cs).
                        string keyAnswer = OmrKey.Normalize(
                            OmrKey.FromExcelCell(worksheet.Cell(row, 2)));

                        if (keyAnswer == null)
                        {
                            ShowMessage(
                                "Invalid Key Answer \"" + values[1] +
                                "\" at Excel row " + row +
                                ". Use 1 to 4, several answers such as 1,2 (or 1/2), or GRACE.",
                                false);

                            return;
                        }

                        values[1] = keyAnswer;

                        answerRows.Add(values);
                    }
                }

                if (answerRows.Count == 0)
                {
                    ShowMessage(
                        "No question records found in the Excel file.",
                        false);

                    return;
                }

                // 7. Save Original Excel File

                string uploadFolder =
                    Server.MapPath("~/UploadedKeyAnswers/");

                if (!Directory.Exists(uploadFolder))
                {
                    Directory.CreateDirectory(uploadFolder);
                }

                string originalFileName =
                    Path.GetFileName(fuKeyAnswers.FileName);

                string storedFileName =
                    Guid.NewGuid().ToString("N") + ".xlsx";

                savedFilePath =
                    Path.Combine(uploadFolder, storedFileName);

                File.WriteAllBytes(savedFilePath, excelBytes);

                // 8. Insert Key Answers and Document Details
                //    in a Single SQL Transaction

                using (SqlConnection con =
                    new SqlConnection(connectionString))
                {
                    con.Open();

                    using (SqlTransaction transaction =
                        con.BeginTransaction())
                    {
                        try
                        {
                            // Check duplicate upload

                            using (SqlCommand checkCmd =
                                new SqlCommand(
                                    @"SELECT COUNT(1)
                                      FROM dbo.KeyAnswers
                                      WHERE ExamCode = @ExamCode
                                      AND SubjectCode = @SubjectCode",
                                    con, transaction))
                            {
                                checkCmd.Parameters.Add(
                                    "@ExamCode",
                                    SqlDbType.VarChar, 20).Value =
                                    examCode;

                                checkCmd.Parameters.Add(
                                    "@SubjectCode",
                                    SqlDbType.VarChar, 5).Value =
                                    subjectCode;

                                int existingRecords =
                                    Convert.ToInt32(
                                        checkCmd.ExecuteScalar());

                                if (existingRecords > 0)
                                {
                                    throw new UserFacingException(
                                        "Key answers already exist for " +
                                        "the selected Exam Code and " +
                                        "Subject Code. Upload cancelled.");
                                }
                            }

                            // Insert Key Answers

                            string insertQuery = @"
                                INSERT INTO dbo.KeyAnswers
                                (
                                    ExamCode,
                                    SubjectCode,
                                    QuestionNo,
                                    MasterAnswer,
                                    Set1, Set2, Set3, Set4,
                                    Set5, Set6, Set7, Set8,
                                    Set9, Set10, Set11, Set12
                                )
                                VALUES
                                (
                                    @ExamCode,
                                    @SubjectCode,
                                    @QuestionNo,
                                    @MasterAnswer,
                                    @Set1, @Set2, @Set3, @Set4,
                                    @Set5, @Set6, @Set7, @Set8,
                                    @Set9, @Set10, @Set11, @Set12
                                )";

                            using (SqlCommand cmd =
                                new SqlCommand(
                                    insertQuery, con, transaction))
                            {
                                cmd.Parameters.Add(
                                    "@ExamCode",
                                    SqlDbType.VarChar, 5);

                                cmd.Parameters.Add(
                                    "@SubjectCode",
                                    SqlDbType.VarChar, 5);

                                cmd.Parameters.Add(
                                    "@QuestionNo",
                                    SqlDbType.Int);

                                cmd.Parameters.Add(
                                    "@MasterAnswer",
                                    SqlDbType.VarChar, 20);

                                // Stored by position: the file's first set
                                // column (Set A for P1, Set M for P2) goes
                                // into Set1, the next into Set2, and so on.
                                string[] setNames =
                                {
                                    "@Set1", "@Set2",
                                    "@Set3", "@Set4",
                                    "@Set5", "@Set6",
                                    "@Set7", "@Set8",
                                    "@Set9", "@Set10",
                                    "@Set11", "@Set12"
                                };

                                foreach (string setName in setNames)
                                {
                                    cmd.Parameters.Add(
                                        setName,
                                        SqlDbType.VarChar, 20);
                                }

                                foreach (string[] values in answerRows)
                                {
                                    cmd.Parameters["@ExamCode"].Value =
                                        examCode;

                                    cmd.Parameters["@SubjectCode"].Value =
                                        subjectCode;

                                    cmd.Parameters["@QuestionNo"].Value =
                                        int.Parse(values[0]);

                                    cmd.Parameters["@MasterAnswer"].Value =
                                        GetDatabaseValue(values[1]);

                                    for (int i = 0; i < 12; i++)
                                    {
                                        cmd.Parameters[setNames[i]].Value =
                                            GetDatabaseValue(
                                                values[i + 2]);
                                    }

                                    cmd.ExecuteNonQuery();
                                }
                            }

                            // Insert Uploaded Document Details

                            string documentQuery = @"
                                INSERT INTO dbo.UploadedKeyAnswerDocuments
                                (
                                    ExamCode,
                                    SubjectCode,
                                    FileName,
                                    FilePath
                                )
                                VALUES
                                (
                                    @ExamCode,
                                    @SubjectCode,
                                    @FileName,
                                    @FilePath
                                )";

                            using (SqlCommand documentCmd =
                                new SqlCommand(
                                    documentQuery, con, transaction))
                            {
                                documentCmd.Parameters.Add(
                                    "@ExamCode",
                                    SqlDbType.VarChar, 50).Value =
                                    examCode;

                                documentCmd.Parameters.Add(
                                    "@SubjectCode",
                                    SqlDbType.VarChar, 5).Value =
                                    subjectCode;

                                documentCmd.Parameters.Add(
                                    "@FileName",
                                    SqlDbType.NVarChar, 255).Value =
                                    originalFileName;

                                documentCmd.Parameters.Add(
                                    "@FilePath",
                                    SqlDbType.NVarChar, 500).Value =
                                    storedFileName;

                                documentCmd.ExecuteNonQuery();
                            }

                            // Commit both insert operations

                            transaction.Commit();

                            uploadCommitted = true;
                        }
                        catch
                        {
                            transaction.Rollback();
                            throw;
                        }
                    }
                }

                // 9. Upload Successful

                string sets = "sets " + setLetters[0] + " to " +
                              setLetters[setLetters.Length - 1];

                AdminAudit.Record(Context, AdminAudit.UploadKeyAnswers,
                    "Exam " + examCode + ", subject " + subjectCode + ": " +
                    answerRows.Count + " key answers (" + sets + ") from file " + originalFileName);

                ShowMessage(
                    answerRows.Count +
                    " key answer records (" + sets + ") and Excel document " +
                    "uploaded successfully.",
                    true);

                BindUploadedDocuments();
            }
            catch (Exception ex)
            {
                // Delete saved file only if database transaction
                // was not successfully committed.

                if (!uploadCommitted &&
                    !string.IsNullOrEmpty(savedFilePath) &&
                    File.Exists(savedFilePath))
                {
                    try
                    {
                        File.Delete(savedFilePath);
                    }
                    catch (Exception cleanupEx)
                    {
                        AppLog.Error("Could not delete key answer file after a failed upload: " +
                                     savedFilePath + Environment.NewLine + cleanupEx);
                    }
                }

                if (uploadCommitted)
                {
                    ShowMessage(ErrorReport.Handle(ex,
                        "Key answer grid refresh after upload",
                        "Upload was successful, but the list of documents could not be refreshed. Please reload the page."),
                        false);
                }
                else
                {
                    ShowMessage(ErrorReport.Handle(ex,
                        "Key answer upload",
                        "Upload failed. Nothing was saved. Please try again."),
                        false);
                }
            }
        }

        // ---------------------------------------------------------
        // DOWNLOAD AND DELETE GRID COMMANDS
        // ---------------------------------------------------------

        protected void gvUploadedDocuments_RowCommand(
            object sender,
            GridViewCommandEventArgs e)
        {
            if (e.CommandName != "DownloadFile" &&
                e.CommandName != "DeleteFile")
            {
                return;
            }

            int documentId;

            if (!int.TryParse(
                Convert.ToString(e.CommandArgument),
                out documentId))
            {
                ShowMessage(
                    "Invalid document selection.", false);

                return;
            }

            try
            {
                if (e.CommandName == "DownloadFile")
                {
                    DownloadDocument(documentId);
                }
                else if (e.CommandName == "DeleteFile")
                {
                    DeleteDocument(documentId);
                }
            }
            catch (Exception ex)
            {
                ShowMessage(ErrorReport.Handle(ex,
                    "Key answer document " + e.CommandName + " " + documentId,
                    "The operation could not be completed. Please try again."), false);

                // A document gone, or of an examination no longer active, drops out of the list.
                if (ex is UserFacingException)
                    BindUploadedDocuments();
            }
        }

        // ---------------------------------------------------------
        // DOWNLOAD DOCUMENT
        // ---------------------------------------------------------

        private void DownloadDocument(int documentId)
        {
            string fileName = "";
            string storedFileName = "";

            using (SqlConnection con =
                new SqlConnection(connectionString))
            {
                // Only a document of an active examination: the list may have
                // been shown before its examination was made inactive.
                string query = @"
                    SELECT d.FileName, d.FilePath
                    FROM dbo.UploadedKeyAnswerDocuments d
                    INNER JOIN dbo.Exam e ON e.ExamCode = d.ExamCode AND e.IsActive = 'Y'
                    WHERE d.DocumentId = @DocumentId";

                using (SqlCommand cmd =
                    new SqlCommand(query, con))
                {
                    cmd.Parameters.Add(
                        "@DocumentId",
                        SqlDbType.Int).Value = documentId;

                    con.Open();

                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        if (!dr.Read())
                        {
                            ShowMessage(
                                "Document not found, or its examination is no longer active.", false);
                            BindUploadedDocuments();
                            return;
                        }

                        fileName =
                            Convert.ToString(dr["FileName"]);

                        storedFileName =
                            Convert.ToString(dr["FilePath"]);
                    }
                }
            }

            // Prevent directory traversal

            storedFileName =
                Path.GetFileName(storedFileName);

            string uploadFolder =
                Server.MapPath("~/UploadedKeyAnswers/");

            string fullPath =
                Path.Combine(uploadFolder, storedFileName);

            if (!File.Exists(fullPath))
            {
                ShowMessage(
                    "The uploaded document is missing from the server.",
                    false);

                return;
            }

            string downloadFileName =
                Path.GetFileName(fileName)
                    .Replace("\"", "")
                    .Replace("\r", "")
                    .Replace("\n", "");

            AdminAudit.Record(Context, AdminAudit.DownloadKeyAnswers,
                "Document " + documentId + ": " + downloadFileName);

            Response.Clear();
            Response.Buffer = true;

            Response.ContentType =
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

            Response.AddHeader(
                "Content-Disposition",
                "attachment; filename=\"" +
                downloadFileName + "\"");

            Response.TransmitFile(fullPath);
            Response.Flush();

            // Stop the page's own HTML being appended to the downloaded file.
            Response.SuppressContent = true;

            Context.ApplicationInstance.CompleteRequest();
        }

        // ---------------------------------------------------------
        // DELETE DOCUMENT
        // ---------------------------------------------------------


        private void DeleteDocument(int documentId)
        {
            string storedFileName = "";
            string examCode = "";
            string subjectCode = "";
            int deletedKeyAnswerCount = 0;

            using (SqlConnection con =
                new SqlConnection(connectionString))
            {
                con.Open();

                using (SqlTransaction transaction =
                    con.BeginTransaction())
                {
                    try
                    {
                        // 1. Get document details (only of an active examination)

                        string selectQuery = @"
                    SELECT d.ExamCode, d.SubjectCode, d.FilePath
                    FROM dbo.UploadedKeyAnswerDocuments d
                    INNER JOIN dbo.Exam e ON e.ExamCode = d.ExamCode AND e.IsActive = 'Y'
                    WHERE d.DocumentId = @DocumentId";

                        using (SqlCommand cmd =
                            new SqlCommand(selectQuery, con, transaction))
                        {
                            cmd.Parameters.Add(
                                "@DocumentId",
                                SqlDbType.Int).Value = documentId;

                            using (SqlDataReader dr = cmd.ExecuteReader())
                            {
                                if (!dr.Read())
                                {
                                    throw new UserFacingException(
                                        "Uploaded document not found, or its examination is no longer active.");
                                }

                                examCode = Convert.ToString(dr["ExamCode"]);
                                subjectCode = Convert.ToString(dr["SubjectCode"]);
                                storedFileName = Convert.ToString(dr["FilePath"]);
                            }
                        }

                        // 2. Delete corresponding KeyAnswers records

                        string deleteKeyAnswersQuery = @"
                    DELETE FROM dbo.KeyAnswers
                    WHERE ExamCode = @ExamCode
                    AND SubjectCode = @SubjectCode";

                        using (SqlCommand cmd =
                            new SqlCommand(
                                deleteKeyAnswersQuery, con, transaction))
                        {
                            cmd.Parameters.Add(
                                "@ExamCode",
                                SqlDbType.VarChar, 5).Value = examCode;

                            cmd.Parameters.Add(
                                "@SubjectCode",
                                SqlDbType.VarChar, 5).Value = subjectCode;

                            deletedKeyAnswerCount =
                                cmd.ExecuteNonQuery();
                        }

                        // 3. Delete uploaded document database record

                        string deleteDocumentQuery = @"
                    DELETE FROM dbo.UploadedKeyAnswerDocuments
                    WHERE DocumentId = @DocumentId";

                        using (SqlCommand cmd =
                            new SqlCommand(
                                deleteDocumentQuery, con, transaction))
                        {
                            cmd.Parameters.Add(
                                "@DocumentId",
                                SqlDbType.Int).Value = documentId;

                            cmd.ExecuteNonQuery();
                        }

                        // 4. Commit both database deletions

                        transaction.Commit();
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                }
            }

            // 5. Delete physical Excel file after database commit

            storedFileName = Path.GetFileName(storedFileName);

            string uploadFolder =
                Server.MapPath("~/UploadedKeyAnswers/");

            string fullPath =
                Path.Combine(uploadFolder, storedFileName);

            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            AdminAudit.Record(Context, AdminAudit.DeleteKeyAnswers,
                "Document " + documentId + " (exam " + examCode + ", subject " + subjectCode + "): " +
                deletedKeyAnswerCount + " key answers deleted");

            // 6. Refresh document grid

            ShowMessage(
                "Document deleted successfully. " +
                deletedKeyAnswerCount +
                " key-answer records deleted for Exam Code " +
                examCode +
                " and Subject Code " + subjectCode + ".",
                true);

            BindUploadedDocuments();
        }



        // ---------------------------------------------------------
        // DATABASE NULL HANDLING
        // ---------------------------------------------------------

        private object GetDatabaseValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return DBNull.Value;

            return value.Trim();
        }

        // ---------------------------------------------------------
        // DISPLAY MESSAGE
        // ---------------------------------------------------------

        private void ShowMessage(
            string message,
            bool success)
        {
            // Encoded: messages may include file or sheet content.
            lblMessage.Text = HttpUtility.HtmlEncode(message);

            lblMessage.ForeColor =
                success ? Color.Green : Color.Red;
        }

        // ---------------------------------------------------------
        // EXAMINATION DROPDOWN SELECTED INDEX CHANGED
        // ---------------------------------------------------------

        protected void ddlExamCode_SelectedIndexChanged(
            object sender,
            EventArgs e)
        {
            if (ddlExamCode.SelectedValue == "---SELECT---")
            {
                ddlSubjectCode.Items.Clear();

                ddlSubjectCode.Items.Insert(
                    0, new ListItem(
                        "---SELECT---", "---SELECT---"));

                ScriptManager.RegisterStartupScript(
                    this,
                    this.GetType(),
                    "alert",
                    "alert('Please select Examination.');",
                    true);

                return;
            }

            if (!ExamStillActive(ddlExamCode.SelectedValue.Trim()))
                return;

            DataTable dt = sh.ExecuteDataTable(
                @"SELECT PaperCode, SubjectDescription
                  FROM Subject
                  WHERE ExamCode = @ExamCode
                  ORDER BY SubjectCode",
                "@ExamCode",
                "@" + ddlExamCode.SelectedValue);

            bindDropDownList(ddlSubjectCode, dt);
        }
    }
}
