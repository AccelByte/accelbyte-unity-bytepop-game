using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using BytePop;
using BytePop.AGS.Access.Legal;

/// <summary>Shows the "Before you play" window on three phone sizes. Start at the signed-out Login screen. No AGS requests.</summary>
public static class VerifyLegal
{
    private const string Output = "Local/Verification/";

    public static string Main()
    {
        var app = UnityEngine.Object.FindAnyObjectByType<ApplicationFlow>();
        if (!Application.isPlaying || app == null || app.loginController.State != AuthenticationState.SignedOut)
            throw new Exception("Start at signed-out Login.");
        Directory.CreateDirectory(Output);
        app.StartCoroutine(Run(app));
        return "Started. No AGS requests or save writes.";
    }

    private static IEnumerator Run(ApplicationFlow app)
    {
        var layout = app.GetComponentInChildren<PortraitLayout>(true);
        var documents = new[]
        {
            new LegalDocument { Name = "Terms of Use", Url = "https://example.com/terms" },
            new LegalDocument { Name = "Privacy Policy", Url = "https://example.com/privacy" }
        };
        string result = "PASSED";
        foreach (var size in new[] { new Vector2Int(320, 568), new Vector2Int(390, 844), new Vector2Int(430, 932) })
        {
            BytePop.Editor.BytePopPreview.SetSize(size.x, size.y);
            yield return new WaitForSecondsRealtime(.3f);
            layout.previewSafeArea = new Rect(0, 34, size.x, size.y - 78);
            layout.Apply();
            foreach (string stage in new[] { "ready", "failed" })
            {
                bool failed = stage == "failed";
                Set(app, nameof(LoginController.LegalDocuments), failed ? Array.Empty<LegalDocument>() : documents);
                Set(app, nameof(LoginController.LoginFailed), failed);
                Set(app, nameof(LoginController.Status), failed ? "Check your connection and try again." : "");
                Set(app, nameof(LoginController.State), AuthenticationState.LegalRequired);
                Invoke(app);
                yield return new WaitForSecondsRealtime(.3f);
                var corners = new Vector3[4];
                ((RectTransform)app.modals.legal.transform).GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    var point = RectTransformUtility.WorldToScreenPoint(null, corner);
                    if (point.x < -1 || point.x > size.x + 1 || point.y < 33 || point.y > size.y - 43) result = $"FAILED: {stage} leaves the safe area at {size}";
                }
                ScreenCapture.CaptureScreenshot(Path.GetFullPath($"{Output}legal-{size.x}-{stage}.png"));
                yield return new WaitForSecondsRealtime(.2f);
            }
        }
        Set(app, nameof(LoginController.LegalDocuments), Array.Empty<LegalDocument>());
        Set(app, nameof(LoginController.LoginFailed), false);
        Set(app, nameof(LoginController.Status), "");
        Set(app, nameof(LoginController.State), AuthenticationState.SignedOut);
        Invoke(app);
        layout.previewSafeArea = null;
        BytePop.Editor.BytePopPreview.Phone();
        layout.Apply();
        File.WriteAllText(Output + "legal-results.txt", result);
    }

    private static void Set(ApplicationFlow app, string property, object value) =>
        typeof(LoginController).GetProperty(property).SetValue(app.loginController, value);

    // The method is private, so nameof can't be used here.
    private static void Invoke(ApplicationFlow app)
    {
        var method = typeof(ApplicationFlow).GetMethod("AuthenticationChanged", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new Exception("ApplicationFlow.AuthenticationChanged was renamed. Update VerifyLegal.");
        method.Invoke(app, null);
    }
}
