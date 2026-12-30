using System;
using System.Collections.Generic;
using System.Linq;

namespace BytePop
{
    /// <summary>
    /// The player's level and current board, as stored in the Cloud Save record. Unsent statistics and reward
    /// bookkeeping stay on the device, so two devices never report the same tiles.
    /// </summary>
    public sealed class CloudProgress
    {
        public int Level;
        /// <summary>Grows by one with every save, so a device can tell when another one has saved since.</summary>
        public int Revision;
        /// <summary>The device that saved this record.</summary>
        public string Writer;
        /// <summary>The board, or null when the record holds only a level or an invalid board.</summary>
        public BytePopState Attempt;

        public static Dictionary<string, object> ToFields(BytePopState state, int revision) => new Dictionary<string, object>
        {
            ["level"] = state.level,
            ["revision"] = revision,
            ["writer"] = state.deviceId,
            ["attemptId"] = state.attemptId,
            ["grid"] = string.Concat(state.grid),
            // One character per cell, '1' = Gold Byte. Records written before Gold Bytes have no field.
            ["gold"] = new string((state.goldBytes ?? Array.Empty<bool>()).Select(g => g ? '1' : '0').ToArray()),
            ["movesLeft"] = state.moves,
            ["pink"] = state.pink,
            ["yellow"] = state.yellow,
            ["completed"] = state.completed,
            ["attemptMoves"] = state.attemptMoves,
            ["pinkTarget"] = state.pinkTarget,
            ["yellowTarget"] = state.yellowTarget,
            ["tileColors"] = state.tileColors
        };

        /// <summary>Returns null when the record has no valid level.</summary>
        public static CloudProgress FromFields(IDictionary<string, object> fields)
        {
            string Text(string key) => fields != null && fields.TryGetValue(key, out var raw) ? raw?.ToString() ?? "" : "";
            int Number(string key, int missing = -1) => int.TryParse(Text(key), out int value) ? value : missing;

            int level = Number("level");
            if (level < 1 || level == int.MaxValue) return null;
            string grid = Text("grid");
            var attempt = new BytePopState
            {
                level = level, attemptId = Text("attemptId"), moves = Number("movesLeft"),
                pink = Number("pink"), yellow = Number("yellow"), attemptMoves = Number("attemptMoves"),
                pinkTarget = Number("pinkTarget"), yellowTarget = Number("yellowTarget"), tileColors = Number("tileColors"),
                completed = string.Equals(Text("completed"), "true", StringComparison.OrdinalIgnoreCase),
                grid = grid.Select(c => c - '0').ToArray(),
                goldBytes = ParseGold(Text("gold"))
            };
            bool valid = attempt.attemptId.Length > 0 && attempt.attemptMoves >= 0 && attempt.pinkTarget >= 0 &&
                attempt.yellowTarget >= 0 && attempt.tileColors >= 0 && BytePopGame.IsValid(attempt);
            return new CloudProgress
            {
                Level = level, Revision = Math.Max(0, Number("revision", 0)), Writer = Text("writer"),
                Attempt = valid ? attempt : null
            };
        }

        // A missing or damaged gold field means no Gold Bytes; it never invalidates the board.
        private static bool[] ParseGold(string text)
        {
            var gold = new bool[BytePopGame.CellCount];
            if (text.Length != gold.Length || text.Any(c => c != '0' && c != '1')) return gold;
            for (int i = 0; i < gold.Length; i++) gold[i] = text[i] == '1';
            return gold;
        }

        /// <summary>True when this record should replace what the device has.</summary>
        public bool Replaces(BytePopState local)
        {
            // Nothing unsaved here: follow the record, including a level edited in the Admin Portal.
            if (!local.cloudWritePending && Level != local.level) return true;
            if (Level != local.level) return Level > local.level;
            bool savedElsewhere = Revision > local.cloudRevision && Writer != local.deviceId;
            if (Attempt == null || !savedElsewhere) return false;
            // Both devices changed this level. A finished level is never replaced by an unfinished one.
            return !local.cloudWritePending || !BytePopGame.IsWon(local) || BytePopGame.IsWon(Attempt);
        }
    }
}
