using System;
using System.Web;

namespace KPSCExamPortal
{
    /// <summary>
    /// The answer key objection pages moved out of the folders named Objections,
    /// which on the server (the IIS application "Objections") read
    /// /Objections/Objections/ and /Objections/Admin/Objections/:
    ///   ~/Objections/        is now ~/AnswerKey/
    ///   ~/Admin/Objections/  is now ~/Admin/AnswerKey/
    /// The old addresses keep working (see ForwardOldAddress).
    /// </summary>
    public static class MovedPages
    {
        /// <summary>Old folder, new folder.</summary>
        private static readonly string[,] Folders =
        {
            { "~/Objections/", "~/AnswerKey/" },
            { "~/Admin/Objections/", "~/Admin/AnswerKey/" },
        };

        /// <summary>
        /// Where an app-relative path (~/...) is now: an old address is changed
        /// to the new one, any other path is returned as it is.
        /// </summary>
        public static string NewPath(string path)
        {
            for (int i = 0; i < Folders.GetLength(0); i++)
            {
                if (path.StartsWith(Folders[i, 0], StringComparison.OrdinalIgnoreCase))
                    return Folders[i, 1] + path.Substring(Folders[i, 0].Length);
            }

            return path;
        }

        /// <summary>
        /// Call from Application_BeginRequest. For an old address:
        ///  - a POST is served by the new page with its form kept: SBI ePay posts
        ///    to the old return and push addresses (SuccessURL, FailureURL and the
        ///    push address SBI has), and a page opened before the move posts back
        ///    to its old address;
        ///  - anything else (bookmarks, links) is redirected there permanently.
        /// Returns true when the request was redirected (the response is complete).
        /// </summary>
        public static bool ForwardOldAddress(HttpContext context)
        {
            HttpRequest request = context.Request;
            string path = request.AppRelativeCurrentExecutionFilePath ?? "";
            string newPath = NewPath(path);

            if (string.Equals(newPath, path, StringComparison.Ordinal))
                return false;

            if (string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
            {
                context.RewritePath(newPath, request.PathInfo, request.Url.Query.TrimStart('?'));
                return false;
            }

            // Straight to the extensionless address FriendlyUrls would redirect to.
            if (newPath.EndsWith(".aspx", StringComparison.OrdinalIgnoreCase))
                newPath = newPath.Substring(0, newPath.Length - ".aspx".Length);

            context.Response.RedirectPermanent(
                VirtualPathUtility.ToAbsolute(newPath) + request.PathInfo + request.Url.Query, false);
            context.ApplicationInstance.CompleteRequest();
            return true;
        }
    }
}
