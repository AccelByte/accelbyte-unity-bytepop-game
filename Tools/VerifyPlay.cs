// Run in Play mode at signed-out Login: unity command "script run" --file Tools/VerifyPlay.cs
//
// Drives the real gameplay UI on an isolated save while signed out, so it makes no sign-in or AGS requests.
// It admits the pages through ApplicationFlow's own AdmitGameplay, as a successful login would.
// Sign-in, Lobby/profile retry and logout are covered by the AuthenticationTests EditMode suite. Hammers,
// purchases, rewards and the Weekly Star Sprint are owned by AGS: verify them with a disposable player.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using BytePop;

public static class VerifyBytePopPlay
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly string temporarySave = Path.Combine(Application.temporaryCachePath, "bytepop-ui-" + Guid.NewGuid() + ".json");
    static readonly List<string> passed = new List<string>();

    public static string Main()
    {
        var c = UnityEngine.Object.FindAnyObjectByType<ApplicationFlow>();
        if (c == null || !Application.isPlaying || c.CurrentScreen != AppScreen.Login || c.loginController.State != AuthenticationState.SignedOut)
            throw new Exception("Open the BytePop scene, enter Play mode, wait for Login and stay signed out.");
        passed.Clear();
        c.StartCoroutine(Guard(Run(c)));
        return "Started UI verification";
    }

    static IEnumerator Guard(IEnumerator run)
    {
        while (true)
        {
            bool next;
            try { next = run.MoveNext(); }
            catch (Exception e) { Write("FAILED: " + e.Message); yield break; }
            if (!next) break;
            yield return run.Current;
        }
        Write("PASSED");
    }

    static void Write(string status)
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "../Local/Verification"));
        File.WriteAllText(Path.Combine(Application.dataPath, "../Local/Verification/play-results.txt"), status + "\n" + string.Join("\n", passed));
    }

    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        passed.Add(name);
    }

    static void Call(ApplicationFlow c, string method) => typeof(ApplicationFlow).GetMethod(method, Private).Invoke(c, null);
    static MobilePages Pages(ApplicationFlow c) => (MobilePages)typeof(ApplicationFlow).GetField("pages", Private).GetValue(c);
    static BytePopState State(ApplicationFlow c) => c.session.Game.State;

    static void Fill(ApplicationFlow c, int color = 0)
    {
        for (int i = 0; i < BytePopGame.CellCount; i++) State(c).grid[i] = color;
    }

    static void TapCell(ApplicationFlow c, int cell) => c.gameplay.board.tiles[cell].button.onClick.Invoke();

    /// <summary>Shows the pages for the current save, as a successful login does.</summary>
    static void Admit(ApplicationFlow c)
    {
        c.login.gameObject.SetActive(false);
        Call(c, "AdmitGameplay");
    }

    /// <summary>Reloads the isolated save and admits it again, as signing in on the same device would.</summary>
    static void Reload(ApplicationFlow c)
    {
        c.modals.HideAll();
        c.session.Initialize(new LocalSave(temporarySave), 42);
        Admit(c);
    }

    static IEnumerator Run(ApplicationFlow c)
    {
        var actual = new LocalSave();
        string saveBefore = File.Exists(actual.Path) ? File.ReadAllText(actual.Path) : null;
        c.session.Initialize(new LocalSave(temporarySave), 42);
        try
        {
            Admit(c);
            var pages = Pages(c);
            var nav = c.gameplay.navigation; // Field names predate the 4-tab layout: play=Home, events=Play, shop=Shop, about=Profile.
            Check(c.CurrentScreen == AppScreen.Gameplay && pages.Current == BytePopTab.Home, "Admission opens the Home tab");
            nav.events.action.button.onClick.Invoke();
            Check(pages.Current == BytePopTab.Play && c.gameplay.board.gameObject.activeInHierarchy, "Play tab shows the board");
            nav.shop.action.button.onClick.Invoke();
            Check(pages.Current == BytePopTab.Shop && !c.gameplay.board.gameObject.activeInHierarchy, "Shop tab opens without AGS services");
            nav.about.action.button.onClick.Invoke();
            Check(pages.Current == BytePopTab.Profile, "Profile tab opens");
            nav.play.action.button.onClick.Invoke();
            Check(pages.Current == BytePopTab.Home, "Home tab opens");
            nav.events.action.button.onClick.Invoke();

            int startFrame = Time.frameCount;
            yield return new WaitForSecondsRealtime(.1f);
            Check(Time.frameCount > startFrame, "Player loop advances");

            int fullMoves = State(c).moves;
            Fill(c); c.gameplay.Refresh(); TapCell(c, 0);
            Check(State(c).moves == fullMoves, "Invalid tile click does not spend a move");
            State(c).grid[8] = State(c).grid[9] = 1; c.gameplay.Refresh(); TapCell(c, 8);
            Check(c.gameplay.Busy, "Pop locks input");
            c.gameplay.boosters.shuffle.action.button.onClick.Invoke(); TapCell(c, 8);
            yield return new WaitForSecondsRealtime(.3f);
            Check(State(c).moves == fullMoves - 1 && State(c).pink == 2 && !c.gameplay.Busy, "Group click pops once and animation completes");

            c.gameplay.boosters.hammer.action.button.onClick.Invoke();
            Check(!c.gameplay.Armed, "Hammer stays disabled without AGS hammer entitlements");

            Fill(c); c.gameplay.Refresh(); c.gameplay.boosters.shuffle.action.button.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Check(c.session.Game.HasMatch() && State(c).moves == fullMoves - 1, "Shuffle recovers a stuck board for free");

            Fill(c); State(c).pink = c.session.Game.PinkTarget; State(c).yellow = c.session.Game.YellowTarget - 2; State(c).moves = 1;
            State(c).grid[0] = State(c).grid[1] = 2; c.gameplay.Refresh(); TapCell(c, 0);
            yield return new WaitForSecondsRealtime(.3f);
            Check(State(c).completed && c.modals.Active == c.modals.complete, "Win opens the level result");
            int level = State(c).level;
            Reload(c);
            Check(c.modals.Active == c.modals.complete && pages.Current == BytePopTab.Play && State(c).level == level, "Completed save restores its result after reload");
            c.modals.complete.next.button.onClick.Invoke();
            Check(c.modals.Active == null && !State(c).completed && State(c).level == level + 1, "Next starts the following level");

            Fill(c); State(c).pink = State(c).yellow = 0; State(c).moves = 1;
            State(c).grid[0] = State(c).grid[1] = 1; c.gameplay.Refresh(); TapCell(c, 0);
            yield return new WaitForSecondsRealtime(.3f);
            Check(State(c).completed && c.modals.Active == c.modals.failed, "Running out of moves opens the retry result");
            Reload(c);
            Check(c.modals.Active == c.modals.failed, "Failed save restores its retry result after reload");
            c.modals.failed.retry.button.onClick.Invoke();
            Check(c.modals.Active == null && !State(c).completed && State(c).moves == fullMoves, "Retry starts a fresh attempt");

            State(c).grid[0] = 2; c.session.Save();
            string attempt = JsonUtility.ToJson(State(c));
            Reload(c);
            Check(c.modals.Active == null && JsonUtility.ToJson(State(c)) == attempt, "Unfinished attempt resumes the same board after reload");
            Check((File.Exists(actual.Path) ? File.ReadAllText(actual.Path) : null) == saveBefore, "User save unchanged by verification");
        }
        finally
        {
            c.session.Initialize();
            Call(c, "ShowLogin");
        }
    }
}
