<%@ Page Title="Objections - Answer Key Objection Portal" Language="C#" MasterPageFile="~/Admin.Master" AutoEventWireup="true" CodeBehind="AdminObjection.aspx.cs" Inherits="KPSCExamPortal.Admin.AnswerKey.AdminObjection" %>
<asp:Content ID="Content1" ContentPlaceHolderID="HeadContent" runat="server">
</asp:Content>
<asp:Content ID="Content2" ContentPlaceHolderID="MainContent" runat="server">
     <link href="<%: ResolveUrl("~/css/Objection.css?v=2") %>" rel="stylesheet" />
    <div class="candidate-panel">
        <div class="panel-heading">
                OBJECTION DETAILS
            </div>

            <div class="candidate-body">
                <div class="row mb-3">
                    <div class="col-md-12">

                        <asp:LinkButton ID="lnkObjectionDetails" runat="server"
                            Text="Objection Details"
                            CssClass="btn btn-primary me-2"
                            OnClick="lnkObjectionDetails_Click" />

                        <asp:LinkButton ID="lnkObjectionSummary" runat="server"
                            Text="Question Wise Objections"
                            CssClass="btn btn-outline-primary me-2"
                            OnClick="lnkObjectionSummary_Click" />

                        <asp:LinkButton ID="lnkCandidateObjections" runat="server"
                            Text="Candidate Wise Objections"
                            CssClass="btn btn-outline-primary me-2"
                            OnClick="lnkCandidateObjections_Click" />

                        <asp:LinkButton ID="lnkVerifyPayments" runat="server"
                            Text="Re-check Pending Payments"
                            CssClass="btn btn-outline-secondary"
                            OnClick="lnkVerifyPayments_Click" />

                        <asp:Label ID="lblVerifyResult" runat="server"
                            CssClass="d-block mt-2 text-muted" />

                    </div>
                </div>
            </div>
            <div class="candidate-body" id="divObjectionDetails" runat="server">
                <div class="row">
                    <%-- Shown 50 at a time; the full list is in the Excel download. --%>
                    <div class="d-flex flex-wrap align-items-center gap-2 mt-2">
                        <asp:Label ID="lblDetailsCount" runat="server" CssClass="fw-bold" />
                        <asp:Button ID="btnDetailsExcel" runat="server"
                            Text="Download all as Excel"
                            CssClass="btn btn-success btn-sm"
                            Visible="false"
                            OnClick="btnDetailsExcel_Click" />
                    </div>
                        <%-- Objection Details Grid --%>
                    <div class="table-responsive mt-3">
                        <asp:GridView ID="gvObjections" runat="server"
                            AutoGenerateColumns="False"
                            CssClass="table table-bordered table-striped table-hover"
                            HeaderStyle-CssClass="table-dark"
                            DataKeyNames="SubjectCode,VersionCode,QuestionNo"
                            EmptyDataText="No objection details added yet."
                            GridLines="None"
                            Width="100%"
                            AllowPaging="True"
                            AllowCustomPaging="True"
                            PageSize="50"
                            OnPageIndexChanging="gvObjections_PageIndexChanging">

                            <Columns>
                                <asp:TemplateField HeaderText="Sl. No.">
                                    <ItemTemplate><%# gvObjections.PageIndex * gvObjections.PageSize + Container.DisplayIndex + 1 %></ItemTemplate>
                                </asp:TemplateField>

                                <asp:BoundField DataField="ExamDesc"
                                   HeaderText="Examination" />

                                <asp:BoundField DataField="SubjectDesc"
                                   HeaderText="Subject" />

                                <asp:BoundField DataField="SubjectCode"
                                   Visible="false" HeaderText="Subjectcode" />

                                <asp:BoundField DataField="VersionCode"
                                    HeaderText="Version Code" />

                                <asp:BoundField DataField="MasterQuestionNo"
                                    HeaderText="Master Q.No" />

                                <asp:BoundField DataField="QuestionNo"
                                    HeaderText="Candidate Q.No" />

                                <asp:BoundField DataField="KeyAnswer"
                                    HeaderText="Key Answer" />

                                <asp:BoundField DataField="CandidateAnswer"
                                    HeaderText="Candidate Answer" />

                                <asp:BoundField DataField="Remarks"
                                    HeaderText="Remarks" />

                                <asp:BoundField DataField="SupportingDocument"
                                    HeaderText="Document" />

                                <asp:BoundField DataField="TransactionId"
                                    HeaderText="Transaction Id" />

                                <asp:BoundField DataField="SubmittedDate"
                                    HeaderText="Submitted Date" />
                                
                            </Columns>
                        </asp:GridView>
                    </div> 
                </div>
            </div>
        
            <div class="candidate-body" id="divObjectionSummary" runat="server" visible="false">
                <div class="row">
                   <%-- Objection Details Grid --%>
                    <div class="table-responsive mt-4">
                        <asp:GridView ID="gvObjectionSummary" runat="server"
                            AutoGenerateColumns="False"
                            CssClass="table table-bordered table-striped table-hover"
                            HeaderStyle-CssClass="table-dark"
                            DataKeyNames="ExamCode,SubjectCode,QuestionNo"
                            EmptyDataText="No objection summary available."
                            GridLines="None"
                            Width="100%"
                            OnRowCommand="gvObjectionSummary_RowCommand">

                            <Columns>
                                <asp:TemplateField HeaderText="Sl. No.">
                                    <ItemTemplate><%# Container.DisplayIndex + 1 %></ItemTemplate>
                                </asp:TemplateField>

                                <asp:BoundField DataField="ExamDesc"
                                   HeaderText="Examination" />

                                <asp:BoundField DataField="SubjectDesc"
                                   HeaderText="Subject" />

                                <asp:BoundField DataField="SubjectCode"
                                   Visible="false" HeaderText="Subjectcode" />

                                <asp:BoundField DataField="QuestionNo"
                                    HeaderText="Master Question Number" />

                                <asp:BoundField DataField="NoOfObjections"
                                    HeaderText="No. Of Objections" />
                                <asp:TemplateField HeaderText="Export Excel">
                                    <ItemTemplate>
                                        <asp:LinkButton ID="lnkExcel" runat="server"
                                            Text="Download Excel"
                                            CssClass="btn btn-success btn-sm"
                                            CommandName="DownloadExcel"
                                            CommandArgument="<%# Container.DataItemIndex %>">
                                        </asp:LinkButton>
                                    </ItemTemplate>
                                </asp:TemplateField>
                                <asp:TemplateField HeaderText="Download">
                                    <ItemTemplate>
                                        <asp:LinkButton ID="lnkDownload" runat="server"
                                            Text="Download ZIP"
                                            CssClass="btn btn-primary btn-sm"
                                            CommandName="DownloadZip"
                                            CommandArgument="<%# Container.DataItemIndex %>">
                                        </asp:LinkButton>
                                    </ItemTemplate>
                                </asp:TemplateField>
                            </Columns>
                        </asp:GridView>
                    </div>
                </div>
            </div>

            <%-- Candidate Wise Objections: everyone's, or one candidate's by registration number --%>
            <div class="candidate-body" id="divCandidateObjections" runat="server" visible="false">
                <p class="text-muted mt-2">Submitted objections of active examinations only: those whose fee payment succeeded.</p>

                <%-- Search: Enter in the box runs the search --%>
                <asp:Panel ID="pnlSearch" runat="server" DefaultButton="btnSearch"
                    CssClass="row g-2 align-items-center mb-3">
                    <div class="col-auto">
                        <label class="form-label mb-0" for="<%= txtRegNo.ClientID %>">Registration Number</label>
                    </div>
                    <div class="col-auto">
                        <asp:TextBox ID="txtRegNo"
                            runat="server"
                            CssClass="form-control"
                            MaxLength="10"
                            autocomplete="off"
                            placeholder="Enter registration number" />
                    </div>
                    <div class="col-auto">
                        <asp:Button ID="btnSearch"
                            runat="server"
                            Text="Search"
                            CssClass="btn btn-primary"
                            CausesValidation="false"
                            OnClick="btnSearch_Click" />
                    </div>
                    <div class="col-auto">
                        <asp:Button ID="btnShowAll"
                            runat="server"
                            Text="Show All"
                            CssClass="btn btn-outline-secondary"
                            CausesValidation="false"
                            OnClick="btnShowAll_Click" />
                    </div>
                </asp:Panel>

                <%-- Number of objections for the search (or for everyone); the
                     Excel holds every row of that list, not only the page shown. --%>
                <div class="d-flex flex-wrap align-items-center gap-2 mb-3">
                    <asp:Label ID="lblCandidateCount" runat="server" CssClass="fw-bold" />
                    <asp:Button ID="btnCandidateExcel" runat="server"
                        Text="Download all as Excel"
                        CssClass="btn btn-success btn-sm"
                        Visible="false"
                        CausesValidation="false"
                        OnClick="btnCandidateExcel_Click" />
                </div>

                <div class="table-responsive">
                    <asp:GridView ID="gvCandidateObjections"
                        runat="server"
                        AutoGenerateColumns="False"
                        CssClass="table table-bordered table-striped table-hover"
                        GridLines="None"
                        Width="100%"
                        AllowPaging="True"
                        PageSize="50"
                        EmptyDataText="No submitted objections found."
                        OnPageIndexChanging="gvCandidateObjections_PageIndexChanging">

                        <Columns>

                            <asp:TemplateField HeaderText="Sl. No.">
                                <ItemTemplate>
                                    <%# Container.DataItemIndex + 1 %>
                                </ItemTemplate>
                            </asp:TemplateField>

                            <asp:BoundField DataField="Regno" HeaderText="Reg. No." />
                            <asp:BoundField DataField="PaperCode" HeaderText="Paper Code" />
                            <asp:BoundField DataField="VersionCode" HeaderText="Version Code" />
                            <asp:BoundField DataField="MasterQuestionNo" HeaderText="Master Q.No" />
                            <asp:BoundField DataField="QuestionNo" HeaderText="Candidate Q.No" />
                            <asp:BoundField DataField="KeyAnswer" HeaderText="Key Answer" />
                            <asp:BoundField DataField="CandidateAnswer" HeaderText="Candidate Answer" />
                            <asp:BoundField DataField="Category" HeaderText="Category" />
                            <asp:BoundField DataField="Remarks" HeaderText="Remarks"
                                ItemStyle-CssClass="text-break" ItemStyle-Width="35%" />

                        </Columns>

                        <HeaderStyle CssClass="table-dark" />
                        <PagerStyle CssClass="grid-pager" />
                    </asp:GridView>
                </div>
            </div>
        </div>
</asp:Content>
