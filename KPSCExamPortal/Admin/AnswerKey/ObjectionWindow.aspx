<%@ Page Title="Objection Windows - KPSC Examination Portal" Language="C#" MasterPageFile="~/Admin.Master" AutoEventWireup="true" CodeBehind="ObjectionWindow.aspx.cs" Inherits="KPSCExamPortal.Admin.AnswerKey.EditObjectionWindow" %>
<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">

    <%-- Text sizes come from css/AdminSite.css; these rules only make the window cards compact --%>
    <style>

        /* Compact window cards: at most 360px wide (full width on a phone),
           little padding, small fields and buttons */
        .window-page .window-card-col { flex: 0 0 auto; width: 100%; max-width: 360px; }
        .window-page .card-header { padding: .3rem .6rem; }
        .window-page .card-body { padding: .5rem .6rem; font-size: 9pt; }
        .window-page .card-body .form-label { margin-bottom: .1rem !important; }
        .window-page .card-body .btn { display: block; margin: 0 auto; }
        .window-page .card-body .mb-3 { margin-bottom: .45rem !important; }
        .window-page .card-body .mb-2 { margin-bottom: .25rem !important; }
        .window-page .card-body .row.g-2 { --bs-gutter-y: .25rem; --bs-gutter-x: .4rem; }
    </style>

    <div class="container window-page mt-4 mb-5" style="max-width: 1140px;">

        <h2 class="panel-heading">OBJECTION WINDOWS</h2>

        <asp:Label ID="lblNoExam" runat="server" CssClass="text-danger fw-bold" Visible="false"
            Text="No active examination has been set up yet." />

        <asp:Label ID="lblMessage" runat="server" />

        <asp:Panel ID="pnlForm" runat="server">

            <div class="d-flex flex-wrap align-items-end gap-3 mb-4">
                <div style="min-width: 280px;">
                    <label class="form-label fw-bold" for="<%= ddlExam.ClientID %>">Examination</label>
                    <asp:DropDownList ID="ddlExam" runat="server" CssClass="form-select exam-select"
                        AutoPostBack="true" OnSelectedIndexChanged="ddlExam_SelectedIndexChanged" />
                </div>
                <div class="ms-auto text-muted pb-2">
                    Server time now: <asp:Label ID="lblNow" runat="server" CssClass="fw-bold text-body" />
                </div>
            </div>

            <div class="row g-3">

                <%-- Answer key objection window: dbo.Exam.ObjectionStart / ObjectionEnd --%>
                <asp:Panel ID="pnlKey" runat="server" CssClass="window-card-col" DefaultButton="btnSaveKey">
                    <div class="card h-100" id="key-window">
                        <div class="card-header d-flex align-items-center gap-2">
                            <span class="fw-bold me-auto">Answer Key Objection</span>
                            <asp:Label ID="lblKeyStatus" runat="server" />
                        </div>
                        <div class="card-body">
                            <div class="row g-2 mb-2">
                                <div class="col-12 fw-bold">Opens</div>
                                <div class="col-7">
                                    <label class="form-label small mb-1" for="<%= txtKeyStartDate.ClientID %>">Date</label>
                                    <asp:TextBox ID="txtKeyStartDate" runat="server" TextMode="Date" CssClass="form-control" />
                                </div>
                                <div class="col-5">
                                    <label class="form-label small mb-1" for="<%= txtKeyStartTime.ClientID %>">Time</label>
                                    <asp:TextBox ID="txtKeyStartTime" runat="server" TextMode="Time" CssClass="form-control" />
                                </div>
                            </div>
                            <div class="row g-2 mb-3">
                                <div class="col-12 fw-bold">Closes</div>
                                <div class="col-7">
                                    <label class="form-label small mb-1" for="<%= txtKeyEndDate.ClientID %>">Date</label>
                                    <asp:TextBox ID="txtKeyEndDate" runat="server" TextMode="Date" CssClass="form-control" />
                                </div>
                                <div class="col-5">
                                    <label class="form-label small mb-1" for="<%= txtKeyEndTime.ClientID %>">Time</label>
                                    <asp:TextBox ID="txtKeyEndTime" runat="server" TextMode="Time" CssClass="form-control" />
                                </div>
                            </div>

                            <asp:Button ID="btnSaveKey" runat="server" Text="Save" CssClass="btn btn-primary"
                                OnClick="btnSaveKey_Click"
                                OnClientClick="return confirm('Save the answer key objection window? Candidates will see the change at once.');" />
                        </div>
                    </div>
                </asp:Panel>

                <%-- Marks objection window: dbo.Exam.MarksObjectionStart / MarksObjectionEnd --%>
                <asp:Panel ID="pnlMarks" runat="server" CssClass="window-card-col" DefaultButton="btnSaveMarks">
                    <div class="card h-100" id="marks-window">
                        <div class="card-header d-flex align-items-center gap-2">
                            <span class="fw-bold me-auto">Marks Objection</span>
                            <asp:Label ID="lblMarksStatus" runat="server" />
                        </div>
                        <div class="card-body">
                            <div class="row g-2 mb-2">
                                <div class="col-12 fw-bold">Opens</div>
                                <div class="col-7">
                                    <label class="form-label small mb-1" for="<%= txtMarksStartDate.ClientID %>">Date</label>
                                    <asp:TextBox ID="txtMarksStartDate" runat="server" TextMode="Date" CssClass="form-control" />
                                </div>
                                <div class="col-5">
                                    <label class="form-label small mb-1" for="<%= txtMarksStartTime.ClientID %>">Time</label>
                                    <asp:TextBox ID="txtMarksStartTime" runat="server" TextMode="Time" CssClass="form-control" />
                                </div>
                            </div>
                            <div class="row g-2 mb-3">
                                <div class="col-12 fw-bold">Closes</div>
                                <div class="col-7">
                                    <label class="form-label small mb-1" for="<%= txtMarksEndDate.ClientID %>">Date</label>
                                    <asp:TextBox ID="txtMarksEndDate" runat="server" TextMode="Date" CssClass="form-control" />
                                </div>
                                <div class="col-5">
                                    <label class="form-label small mb-1" for="<%= txtMarksEndTime.ClientID %>">Time</label>
                                    <asp:TextBox ID="txtMarksEndTime" runat="server" TextMode="Time" CssClass="form-control" />
                                </div>
                            </div>

                            <asp:Button ID="btnSaveMarks" runat="server" Text="Save" CssClass="btn btn-primary"
                                OnClick="btnSaveMarks_Click"
                                OnClientClick="return confirm('Save the marks objection window? Candidates will see the change at once.');" />
                        </div>
                    </div>
                </asp:Panel>

            </div>

        </asp:Panel>
    </div>

</asp:Content>
