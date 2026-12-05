<%@ Page Language="C#" %>
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8" />
    <title>ASP.NET Test Page</title>
    <style>
        body { font-family: Segoe UI, Arial, sans-serif; background: #f4f6f9; color: #222; margin: 0; padding: 40px 16px; }
        .box { max-width: 560px; margin: 0 auto; background: #fff; border-radius: 8px; padding: 28px; box-shadow: 0 2px 8px rgba(0,0,0,.08); }
        h1 { color: #1a7f37; font-size: 24px; margin-top: 0; }
        td { padding: 4px 12px 4px 0; vertical-align: top; }
        td:first-child { font-weight: bold; white-space: nowrap; }
    </style>
</head>
<body>
    <div class="box">
        <h1>ASP.NET is working</h1>
        <table>
            <tr><td>Server</td><td><%: Environment.MachineName %></td></tr>
            <tr><td>Server time</td><td><%: DateTime.Now.ToString("dd-MM-yyyy HH:mm:ss") %></td></tr>
            <tr><td>.NET CLR</td><td><%: Environment.Version %></td></tr>
            <tr><td>64-bit process</td><td><%: Environment.Is64BitProcess %></td></tr>
            <tr><td>Runs as</td><td><%: System.Security.Principal.WindowsIdentity.GetCurrent().Name %></td></tr>
            <tr><td>HTTPS</td><td><%: Request.IsSecureConnection %></td></tr>
            <tr><td>Folder</td><td><%: Server.MapPath("~") %></td></tr>
        </table>
    </div>
</body>
</html>
