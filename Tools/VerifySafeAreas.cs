// Run in Play mode at signed-out Login: unity command "script run" --file Tools/VerifySafeAreas.cs
//
// Checks Login, every tab page and a modal against simulated top/bottom insets at three phone sizes.
// The pages are shown on an isolated save while signed out, so no sign-in or AGS requests are made.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using BytePop.AGS.Monetization;
using BytePop;

public static class VerifySafeAreas
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static string Main()
    {
        var f = UnityEngine.Object.FindAnyObjectByType<ApplicationFlow>();
        if (!Application.isPlaying || f == null || f.CurrentScreen != AppScreen.Login || f.loginController.State != AuthenticationState.SignedOut)
            throw new Exception("Enter Play mode, wait for Login and log out before verification.");
        f.StartCoroutine(Run(f));
        return "Checking simulated safe areas";
    }

    static void Inside(RectTransform child, RectTransform safe)
    {
        var corners = new Vector3[4];
        child.GetWorldCorners(corners);
        foreach (var point in corners)
        {
            var p = safe.InverseTransformPoint(point);
            var r = safe.rect;
            r.xMin -= 1; r.yMin -= 1; r.xMax += 1; r.yMax += 1;
            if (!r.Contains(p)) throw new Exception(child.name + " outside safe area");
        }
    }

    static void Call(ApplicationFlow f, string method) => typeof(ApplicationFlow).GetMethod(method, Private).Invoke(f, null);
    static MobilePages Pages(ApplicationFlow f) => (MobilePages)typeof(ApplicationFlow).GetField("pages", Private).GetValue(f);

    static void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.GetFullPath("Local/Verification/safe-" + name + ".png"));

    static void CheckShop(ApplicationFlow flow)
    {
        var pages = Pages(flow);
        var commerce = new BytePopCommerce(flow, null, "layout-preview");
        var offers = typeof(BytePopCommerce).GetProperty(nameof(BytePopCommerce.Offers));
        offers.SetValue(commerce, Array.Empty<ShopOffer>());
        pages.RenderShop(commerce, null);
        pages.SetShopLoading(true);
        var viewport = (RectTransform)flow.gameplay.content.Find("Shop");
        if (viewport.gameObject.activeSelf) throw new Exception("Shop visible behind loading overlay");
        pages.SetShopLoading(false);
        var items = (RectTransform)viewport.Find("Content/Offers");
        if (!items.Find("Empty shop").gameObject.activeSelf) throw new Exception("Empty catalog missing");
        var sample = new ShopOffer
        {
            Title = "Hammer Booster", DiscountedPrice = 123456789,
            Description = "Clear a goal tile without using a move. " + "Choose a pink or yellow tile on the board."
        };
        offers.SetValue(commerce, new[] { sample, sample, sample, sample, sample });
        pages.RenderShop(commerce, null);
        Canvas.ForceUpdateCanvases();
        var rows = items.GetComponentsInChildren<ShopItemRowView>();
        if (rows.Length != 5) throw new Exception("Missing catalog rows");
        for (int i = 0; i < rows.Length; i++)
        {
            var panel = (RectTransform)rows[i].transform.parent;
            Inside(rows[i].description.rectTransform, panel);
            Inside(rows[i].price.rectTransform, panel);
            if (rows[i].description.rectTransform.rect.height + 1 < rows[i].description.preferredHeight)
                throw new Exception("Offer description clipped");
            if (i > 0 && panel.anchoredPosition.y + panel.rect.yMax >
                ((RectTransform)rows[i-1].transform.parent).anchoredPosition.y + ((RectTransform)rows[i-1].transform.parent).rect.yMin - 11)
                throw new Exception("Shop rows overlap or lost spacing");
        }
        viewport.GetComponent<ScrollRect>().verticalNormalizedPosition = 0;
        Canvas.ForceUpdateCanvases();
        Inside((RectTransform)rows[rows.Length - 1].transform.parent, viewport);
    }

    static IEnumerator Run(ApplicationFlow f)
    {
        var layout = f.GetComponentInChildren<PortraitLayout>(true);
        f.session.Initialize(new LocalSave(Path.Combine(Application.temporaryCachePath, "bytepop-safe-" + Guid.NewGuid() + ".json")), 42);
        try
        {
            foreach (var size in new[] { new Vector2Int(320, 568), new Vector2Int(390, 844), new Vector2Int(430, 932) })
            {
                BytePop.Editor.BytePopPreview.SetSize(size.x, size.y);
                yield return new WaitForSecondsRealtime(.2f);
                layout.previewSafeArea = new Rect(0, 34, size.x, size.y - 78);
                layout.Apply();
                yield return null;
                Inside(f.login.GetComponentInChildren<PortraitScreenLayout>().design, layout.safeArea);
                Capture(size.x + "-login");
                yield return new WaitForSecondsRealtime(.15f);

                // AdmitGameplay is what a successful login runs; it shows the pages for the current save.
                f.login.gameObject.SetActive(false);
                Call(f, "AdmitGameplay");
                foreach (BytePopTab tab in Enum.GetValues(typeof(BytePopTab)))
                {
                    Pages(f).Show(tab);
                    Call(f, "RefreshPages");
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Inside((RectTransform)f.gameplay.navigation.transform, layout.safeArea);
                    if (tab == BytePopTab.Play)
                    {
                        var board = (RectTransform)f.gameplay.board.transform;
                        Inside(board, (RectTransform)board.parent);
                        var position = board.position;
                        var pill = f.gameplay.GetComponentInChildren<BoardFeedback>();
                        pill.Show("Board shuffled! No moves used.");
                        yield return null;
                        var rect = (RectTransform)pill.transform;
                        Inside(rect, layout.safeArea);
                        if (rect.TransformPoint(rect.rect.min).y <= board.TransformPoint(board.rect.max).y ||
                            board.position != position || pill.GetComponent<CanvasGroup>().alpha != 1)
                            throw new Exception("Gameplay feedback overlaps or shifts the board");
                        var controls = f.gameplay.boosters.GetComponentsInChildren<BoosterButtonView>();
                        if (controls.Length != 3) throw new Exception("Missing toolbar action");
                        foreach (var control in controls)
                            if (Mathf.Abs(((RectTransform)control.transform).rect.width - ((RectTransform)controls[0].transform).rect.width) > 1)
                                throw new Exception("Toolbar button widths differ");
                    }
                    if (tab == BytePopTab.Shop) CheckShop(f);
                    if (tab == BytePopTab.Events)
                    {
                        var page = (RectTransform)f.gameplay.content.Find("Weekly events");
                        var title = page.Find("Content/Weekly challenge card/Challenge heading/Label").GetComponent<Text>();
                        title.text = "Weekend Star Sprint for Byte Pop players collecting pink and yellow tiles";
                        Canvas.ForceUpdateCanvases();
                        if (title.rectTransform.rect.height + 1 < title.preferredHeight) throw new Exception("Challenge title clipped");
                        page.GetComponent<ScrollRect>().verticalNormalizedPosition = 0;
                        Inside((RectTransform)page.Find("Content/Back to Home"), page);
                    }
                    Capture(size.x + "-" + tab.ToString().ToLowerInvariant());
                    yield return new WaitForSecondsRealtime(.15f);
                    if (tab == BytePopTab.Play)
                    {
                        var pill = f.gameplay.GetComponentInChildren<BoardFeedback>();
                        var position = f.gameplay.board.transform.position;
                        yield return new WaitForSecondsRealtime(2.3f);
                        if (!pill.gameObject.activeInHierarchy || pill.GetComponent<CanvasGroup>().alpha != 0 ||
                            f.gameplay.board.transform.position != position)
                            throw new Exception("Fading feedback changed the board layout");
                    }
                }

                Call(f, "ShowHowToPlay");
                yield return null;
                Canvas.ForceUpdateCanvases();
                Inside((RectTransform)f.modals.howToPlay.transform, layout.safeArea);
                var backdrop = (RectTransform)f.modals.backdrop.transform;
                var canvas = (RectTransform)f.GetComponentInChildren<Canvas>().transform;
                if (Vector2.Distance(backdrop.rect.size, canvas.rect.size) > .1f) throw new Exception("Backdrop does not fill screen");
                Capture(size.x + "-modal");
                yield return new WaitForSecondsRealtime(.15f);
                Call(f, "ShowLogin");
            }
            File.WriteAllText("Local/Verification/safe-area-results.txt",
                "PASSED: login, every tab page, board, navigation and How to Play stay within simulated top 44 / bottom 34 insets at all three sizes; dimmer fills Canvas.");
        }
        finally
        {
            layout.previewSafeArea = null;
            f.session.Initialize();
            Call(f, "ShowLogin");
            BytePop.Editor.BytePopPreview.Phone();
            layout.Apply();
        }
    }
}
