<%@ Page Title="SBI ePay Connection Check - KPSC Examination Portal" Language="C#" MasterPageFile="~/Admin.Master" AutoEventWireup="true" CodeBehind="SbiConnectionCheck.aspx.cs" Inherits="KPSCExamPortal.Admin.SbiConnectionCheck" %>
<asp:Content ID="Content1" ContentPlaceHolderID="MainContent" runat="server">

    <div class="container mt-4 mb-5">

        <h2 class="panel-heading">SBI ePAY CONNECTION CHECK</h2>
        <p class="text-muted">
            Tests, from this server, the connection the portal uses to check payments with SBI ePay
            (the status query): name lookup, network connection, secure (TLS) connection and the
            status query itself. Nothing is paid or changed. The check is recorded in the audit trail.
        </p>

        <asp:Panel ID="pnlRun" runat="server" DefaultButton="btnRun" CssClass="row g-2 align-items-end mb-3">
            <div class="col-12 col-md-4">
                <label class="form-label mb-0" for="<%= txtOrderNo.ClientID %>">Order number (optional)</label>
                <asp:TextBox ID="txtOrderNo" runat="server" MaxLength="20" CssClass="form-control"
                    placeholder="K2612051318337389835" />
                <small class="text-muted">Leave empty to ask about an order that does not exist.</small>
            </div>
            <div class="col-12 col-md-3">
                <asp:Button ID="btnRun" runat="server" Text="Run check" CssClass="btn btn-primary"
                    CausesValidation="false" OnClick="btnRun_Click" />
            </div>
        </asp:Panel>

        <asp:Label ID="lblError" runat="server" CssClass="text-danger fw-bold d-block mb-3" />

        <asp:Panel ID="pnlResult" runat="server" Visible="false">
            <div class="alert mb-3" id="divSummary" runat="server">
                <asp:Literal ID="litSummary" runat="server" Mode="Encode" />
            </div>
            <div class="table-responsive">
                <asp:Literal ID="litTable" runat="server" Mode="PassThrough" />
            </div>
        </asp:Panel>

    </div>

</asp:Content>
