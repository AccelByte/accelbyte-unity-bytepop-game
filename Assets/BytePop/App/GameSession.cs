using System;
using UnityEngine;
namespace BytePop
{
    public sealed class GameSession : MonoBehaviour
    {
        public BytePopGame Game { get; private set; }
        public event Action SaveFailed;
        public event Action ProgressSaved;
        private LocalSave save;
        public BytePopRuleValues Rules { get; private set; }
        private LocalSave originalSave;
        public void Initialize(LocalSave storage=null,int? seed=null, BytePopRuleValues rules=null)
        {
            originalSave=save=storage??new LocalSave();
            Rules=rules??BytePopRules.Load();
            Game=new BytePopGame(save.Load(),seed,Rules);
        }
        private string activePlayer;
        private int restoredLevelFloor;
        private bool attemptChanged;
        /// <summary>Counts board changes, so a finished upload knows whether the player has moved since.</summary>
        public int Changes { get; private set; }

        public void RestorePlayer(string playerId, bool cloudRead, CloudProgress cloud)
        {
            activePlayer = playerId;
            restoredLevelFloor = 0;
            attemptChanged = false;
            save = new LocalSave(originalSave.Path + "." + playerId);
            var cached = save.Load();
            Game = new BytePopGame(cached,rules:Rules);
            Game.State.winsToReport ??= new System.Collections.Generic.List<PendingStatistic>();
            if (cached == null) Game.State.legacyImportPending = true;
            if (cloudRead) ResolveCloudRead(cloud);
            else Save();
        }

        /// <summary>Deletes a player's progress from this device. Pausing or quitting does not write it again.</summary>
        public void ForgetPlayer(string playerId)
        {
            new LocalSave(originalSave.Path + "." + playerId).Delete();
            if (originalSave.Load()?.legacyOwner == playerId) originalSave.Delete();
            if (activePlayer != playerId) return;
            activePlayer = null;
            save = null;
        }

        /// <summary>Compares the Cloud Save record with this device. Returns true when the board was replaced.</summary>
        public bool ResolveCloudRead(CloudProgress cloud)
        {
            var state = Game.State;
            if (cloud == null && state.legacyImportPending)
            {
                var legacy = originalSave.Load();
                if (legacy != null && (string.IsNullOrEmpty(legacy.legacyOwner) || legacy.legacyOwner == activePlayer))
                {
                    // Bind the original save first so a restart during import cannot copy it to another account.
                    legacy.legacyOwner = activePlayer;
                    if (originalSave.Write(legacy))
                    {
                        if (state.level == Rules.startingLevel && state.moves == (state.attemptMoves > 0 ? state.attemptMoves : BytePopRuleValues.LegacyMoves) && !attemptChanged && !state.completed &&
                            state.winsToReport.Count == 0 && !HasUnsentCounters(state))
                        {
                            Game = new BytePopGame(legacy,rules:Rules);
                            state = Game.State;
                            state.winsToReport ??= new System.Collections.Generic.List<PendingStatistic>();
                        }
                        else restoredLevelFloor = Math.Max(restoredLevelFloor, legacy.level);
                    }
                }
            }
            state.legacyImportPending = false;
            bool replaced = cloud?.Replaces(state) == true;
            if (replaced)
            {
                if (cloud.Attempt != null) Game.Continue(cloud.Attempt);
                else
                {
                    state.level = cloud.Level;
                    Game.ResetAttempt();
                }
                state.cloudWritePending = false;
            }
            else if (cloud == null) state.cloudWritePending = true;
            state.cloudRevision = cloud?.Revision ?? 0;
            Save();
            return replaced;
        }

        /// <summary>Records a finished upload. Moves made while it was running still need another one.</summary>
        public void CloudSaved(int revision, int changes)
        {
            Game.State.cloudRevision = revision;
            if (changes == Changes) Game.State.cloudWritePending = false;
            Save();
        }

        /// <summary>Tiles, yellow or gold counts that AGS has not confirmed yet.</summary>
        public static bool HasUnsentCounters(BytePopState state) =>
            state.tilesToReport > 0 || state.yellowToReport > 0 || state.goldToReport > 0 ||
            PendingStatistic.IsPending(state.tileBatch) || PendingStatistic.IsPending(state.yellowBatch) ||
            PendingStatistic.IsPending(state.goldBatch);

        private void MarkChanged()
        {
            attemptChanged = true;
            Changes++;
            Game.State.cloudWritePending = true;
        }
        public bool Save()
        {
            if(Game==null||save==null)return true;
            bool ok=save.Write(Game.State);if(!ok)SaveFailed?.Invoke();return ok;
        }
        /// <summary>Applies a tap and queues the tiles (and any win) for the AGS statistics sync.</summary>
        public MoveResult Tap(int cell,bool hammer)
        {
            var result=Game.Tap(cell,hammer);
            if (!result.Accepted) return result;
            MarkChanged();
            Game.State.tilesToReport += result.Cells.Length;
            Game.State.yellowToReport += result.YellowCollected;
            Game.State.goldToReport += result.GoldCollected;
            if (result.Won) Game.State.winsToReport.Add(new PendingStatistic
            {
                // Every device that continued this board shares its ID, so AGS can show the win was already counted.
                id = Game.State.attemptId, amount = 1, level = Game.State.level
            });
            if (Save() && result.Won) ProgressSaved?.Invoke();
            return result;
        }
        public bool Shuffle(){if(!Game.Shuffle())return false;MarkChanged();Save();return true;}
        public void NextLevel()
        {
            Game.NextLevel();
            Game.State.level = Math.Max(Game.State.level, restoredLevelFloor);
            MarkChanged();
            if (Save()) ProgressSaved?.Invoke();
        }
        public void RetryLevel(){MarkChanged();Game.ResetAttempt();Save();}
        private void OnApplicationPause(bool paused){if(paused)Save();}
        private void OnApplicationQuit()=>Save();
    }
}
