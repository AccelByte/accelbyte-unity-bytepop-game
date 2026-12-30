using System;
using System.Collections.Generic;
namespace BytePop
{
    [Serializable] public sealed class BytePopState
    {
        public int version = 1;
        public int[] grid = new int[BytePopGame.CellCount];
        // Gold Byte overlay per cell. The colour underneath stays in grid. Older saves have none.
        public bool[] goldBytes = new bool[BytePopGame.CellCount];
        // Zero values identify a legacy save, which used fixed attempt limits.
        public int attemptMoves, pinkTarget, yellowTarget, tileColors;
        public int level = BytePopRuleValues.LegacyLevel, moves = BytePopRuleValues.LegacyMoves, yellow, pink;
        public bool completed;
        public bool cloudWritePending, legacyImportPending;
        public string legacyOwner;
        // cloudWritePending means this board has changes that Cloud Save does not have yet.
        public string attemptId, deviceId;
        public int cloudRevision;
        public int tilesToReport, rewardCheckLevel, rewardBalanceBefore, expectedLevelCredit, rewardAmountForLevel;
        public PendingStatistic tileBatch;
        // Weekly challenge counters, batched the same way as tiles.
        public int yellowToReport, goldToReport;
        public PendingStatistic yellowBatch, goldBatch;
        public List<PendingStatistic> winsToReport = new List<PendingStatistic>();
    }

    [Serializable] public sealed class PendingStatistic
    {
        public string id;
        public int amount, level;
        public bool submitted, rewardResolved;
        public int expectedReward;
        public int walletBefore = -1;

        /// <summary>
        /// JsonUtility cannot store null for a nested object, so an empty batch comes back from a save as an
        /// instance without an id. Only a batch with an id is waiting to be sent.
        /// </summary>
        public static bool IsPending(PendingStatistic batch) => batch != null && !string.IsNullOrEmpty(batch.id);
    }
    public sealed class MoveResult
    {
        public int[] Cells = Array.Empty<int>();
        public string Message;
        public bool Accepted, UsedHammer, Won, Lost;
        /// <summary>Gold Bytes collected by this tap (0 or 1). A gold tap pops no tile and uses no move.</summary>
        public int GoldCollected;
        public int GoldCell = -1;
        /// <summary>Yellow tiles popped by this tap, counted the same way as the level's yellow total.</summary>
        public int YellowCollected;
    }
    // Pure C# rules ported from the HTML; only popped cells refill.
    public sealed class BytePopGame
    {
        public const int Size = 7, CellCount = Size * Size;
        public BytePopRuleValues Rules { get; }
        public int PinkTarget => State.pinkTarget > 0 ? State.pinkTarget : BytePopRuleValues.LegacyTarget;
        public int YellowTarget => State.yellowTarget > 0 ? State.yellowTarget : BytePopRuleValues.LegacyTarget;
        private int TileColors => State.tileColors > 0 ? State.tileColors : BytePopRuleValues.LegacyColors;
        public BytePopState State { get; }
        private readonly Random random;
        public BytePopGame(BytePopState saved = null, int? seed = null, BytePopRuleValues rules = null)
        {
            random = seed.HasValue ? new Random(seed.Value) : new Random();
            Rules = rules ?? new BytePopRuleValues();
            State = saved ?? new BytePopState { level = Rules.startingLevel };
            State.goldBytes = NormalizedGold(State.goldBytes);
            if (saved == null) ResetAttempt();
            if (string.IsNullOrEmpty(State.attemptId)) State.attemptId = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(State.deviceId)) State.deviceId = Guid.NewGuid().ToString("N");
        }
        public bool Needed(int c) => c == 1 ? State.pink < PinkTarget : c == 2 && State.yellow < YellowTarget;
        public bool Won => State.pink >= PinkTarget && State.yellow >= YellowTarget;
        public bool CanPlay => !State.completed && State.moves > 0;
        public bool IsGold(int cell) => (uint)cell < CellCount && State.goldBytes[cell];
        public int GoldCount { get { int n = 0; foreach (bool g in State.goldBytes) if (g) n++; return n; } }
        /// <summary>Touching tiles of the start tile's colour. Gold Bytes are never part of a group and split groups.</summary>
        public int[] Group(int start)
        {
            var found = new List<int>(); var todo = new Stack<int>(); var seen = new bool[CellCount];
            if (IsGold(start)) return new[] { start };
            todo.Push(start); seen[start] = true;
            while (todo.Count > 0)
            {
                int i = todo.Pop(); found.Add(i); int row = i / Size, col = i % Size;
                Visit(row - 1, col); Visit(row + 1, col); Visit(row, col - 1); Visit(row, col + 1);
            }
            return found.ToArray();
            void Visit(int row, int col)
            {
                if (row < 0 || row >= Size || col < 0 || col >= Size) return;
                int i = row * Size + col;
                if (seen[i] || State.goldBytes[i] || State.grid[i] != State.grid[start]) return;
                seen[i] = true; todo.Push(i);
            }
        }
        public bool HasMatch()
        {
            bool Pair(int a, int b) => !State.goldBytes[a] && !State.goldBytes[b] && State.grid[a] == State.grid[b];
            for (int i = 0; i < CellCount; i++)
                if (Needed(State.grid[i]) && ((i % Size < Size - 1 && Pair(i, i + 1)) ||
                    (i / Size < Size - 1 && Pair(i, i + Size)))) return true;
            return false;
        }
        /// <summary>
        /// Collects a Gold Byte, or pops a group, or one tile with the hammer. The caller consumes the hammer in AGS
        /// first, except on a Gold Byte: collecting one never uses the hammer, a move or a goal.
        /// </summary>
        public MoveResult Tap(int index, bool hammer)
        {
            var r = new MoveResult();
            if (!CanPlay || index < 0 || index >= CellCount) return r;
            if (State.goldBytes[index])
            {
                // The tile underneath stays and becomes an ordinary tile again.
                State.goldBytes[index] = false;
                r.Accepted = true; r.GoldCollected = 1; r.GoldCell = index;
                r.Message = !HasMatch() ? "No goal-colour matches left. Tap Shuffle to continue!" : "Gold Byte collected! No move used.";
                return r;
            }
            int color = State.grid[index];
            if (!Needed(color))
            {
                r.Message = color == 1 || color == 2 ? "That goal is complete. Collect the other colour!" : "Only pink and yellow count towards this level.";
                return r;
            }
            int[] cells = hammer ? new[] { index } : Group(index);
            if (cells.Length < 2 && !hammer)
            { r.Message = "Find 2 or more touching tiles of that colour, or use the hammer."; return r; }
            r.Accepted = true; r.Cells = cells; r.UsedHammer = hammer;
            if (!hammer) State.moves--;
            foreach (int i in cells)
            {
                if (State.grid[i] == 1) State.pink++;
                if (State.grid[i] == 2) { State.yellow++; r.YellowCollected++; }
                State.grid[i] = random.Next(TileColors);
            }
            if (Won) { State.completed = true; r.Won = true; }
            else if (State.moves == 0) { State.completed = true; r.Lost = true; }
            // RNG is only drawn when gold can spawn, so boards with gold turned off replay exactly as before.
            if (!hammer && !State.completed && Rules.goldSpawnChance > 0 && random.NextDouble() < Rules.goldSpawnChance)
                PlaceGold(1, null);
            r.Message = !HasMatch() && !State.completed ? "No goal-colour matches left. Tap Shuffle to continue!" :
                hammer ? "Hammer collected one goal tile! No move used." : $"Popped {cells.Length} goal tiles!";
            return r;
        }
        public bool Shuffle()
        {
            if (!CanPlay) return false;
            int[] original = (int[])State.grid.Clone();
            bool[] originalGold = (bool[])State.goldBytes.Clone();
            for (int attempt = 0; attempt < 120; attempt++)
            {
                Array.Copy(original, State.grid, CellCount);
                Array.Copy(originalGold, State.goldBytes, CellCount);
                // A Gold Byte moves together with its tile, so the gold count never changes.
                for (int i = CellCount - 1; i > 0; i--)
                {
                    int j = random.Next(i+1); (State.grid[i], State.grid[j]) = (State.grid[j], State.grid[i]);
                    (State.goldBytes[i], State.goldBytes[j]) = (State.goldBytes[j], State.goldBytes[i]);
                }
                bool changed = false;
                for (int i = 0; i < CellCount; i++) changed |= State.grid[i] != original[i];
                if (HasMatch() && changed) break;
            }
            if (!HasMatch())
            {
                // New colours; the Gold Bytes stay where the last arrangement put them.
                for (int i = 0; i < CellCount; i++) State.grid[i] = random.Next(TileColors);
                if (!HasMatch())
                {
                    int a = 23, b = 24;
                    if (State.goldBytes[a] || State.goldBytes[b]) FindFreePair(out a, out b);
                    State.grid[a] = State.grid[b] = Needed(1) ? 1 : 2;
                }
            }
            return true;
        }

        // Two side-by-side cells without gold. At most maxGoldBytes of 49 cells are gold, so one always exists.
        private void FindFreePair(out int a, out int b)
        {
            for (int i = 0; i < CellCount; i++)
                if (i % Size < Size - 1 && !State.goldBytes[i] && !State.goldBytes[i + 1]) { a = i; b = i + 1; return; }
            Array.Clear(State.goldBytes, 0, CellCount);
            a = 23; b = 24;
        }

        /// <summary>
        /// Adds up to count Gold Bytes on random cells, up to maxGoldBytes. A cell is skipped when gold there
        /// would remove the board's last valid match.
        /// </summary>
        private void PlaceGold(int count, ICollection<int> avoid)
        {
            int cap = Math.Max(0, Rules.maxGoldBytes);
            if (count <= 0 || GoldCount >= cap) return;
            var cells = new List<int>();
            for (int i = 0; i < CellCount; i++)
                if (!State.goldBytes[i] && (avoid == null || !avoid.Contains(i))) cells.Add(i);
            for (int i = cells.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (cells[i], cells[j]) = (cells[j], cells[i]); }
            bool hadMatch = HasMatch();
            int placed = 0;
            foreach (int cell in cells)
            {
                if (placed >= count || GoldCount >= cap) break;
                State.goldBytes[cell] = true;
                if (hadMatch && !HasMatch()) State.goldBytes[cell] = false;
                else placed++;
            }
        }

        private static bool[] NormalizedGold(bool[] gold)
        {
            var result = new bool[CellCount];
            if (gold != null) Array.Copy(gold, result, Math.Min(gold.Length, CellCount));
            return result;
        }
        public void NextLevel() { State.level++; ResetAttempt(); }
        public void ResetAttempt()
        {
            State.attemptId = Guid.NewGuid().ToString("N");
            State.moves = State.attemptMoves = Math.Max(1, Rules.moves);
            State.pinkTarget = Math.Max(1, Rules.pinkTarget);
            State.yellowTarget = Math.Max(1, Rules.yellowTarget);
            State.tileColors = Math.Max(3, Math.Min(BytePopRuleValues.LegacyColors, Rules.tileColors)); State.yellow = State.pink = 0; State.completed = false;
            for (int i = 0; i < CellCount; i++) State.grid[i] = random.Next(TileColors);
            foreach (int i in Rules.pinkSeedCells ?? Array.Empty<int>()) if ((uint)i < CellCount) State.grid[i] = 1;
            foreach (int i in Rules.yellowSeedCells ?? Array.Empty<int>()) if ((uint)i < CellCount) State.grid[i] = 2;
            State.goldBytes = new bool[CellCount];
            int initialGold = Math.Min(Rules.initialGoldBytes, Rules.maxGoldBytes);
            if (initialGold > 0)
            {
                // Keep the starter matches whole.
                var seeds = new HashSet<int>(Rules.pinkSeedCells ?? Array.Empty<int>());
                seeds.UnionWith(Rules.yellowSeedCells ?? Array.Empty<int>());
                PlaceGold(initialGold, seeds);
            }
        }
        /// <summary>Continues a board from another device. Statistics waiting to be sent from here are kept.</summary>
        public void Continue(BytePopState attempt)
        {
            State.level = attempt.level;
            State.attemptId = attempt.attemptId;
            State.grid = (int[])attempt.grid.Clone();
            State.goldBytes = NormalizedGold(attempt.goldBytes);
            State.moves = attempt.moves;
            State.pink = attempt.pink;
            State.yellow = attempt.yellow;
            State.completed = attempt.completed;
            State.attemptMoves = attempt.attemptMoves;
            State.pinkTarget = attempt.pinkTarget;
            State.yellowTarget = attempt.yellowTarget;
            State.tileColors = attempt.tileColors;
        }
        public static bool IsWon(BytePopState s) =>
            s.pink >= (s.pinkTarget > 0 ? s.pinkTarget : BytePopRuleValues.LegacyTarget) &&
            s.yellow >= (s.yellowTarget > 0 ? s.yellowTarget : BytePopRuleValues.LegacyTarget);
        public static bool IsValid(BytePopState s)
        {
            if (s == null || s.version != 1 || s.grid == null || s.grid.Length != CellCount || s.level < 1 ||
                s.moves < 0 || s.moves > (s.attemptMoves > 0 ? s.attemptMoves : BytePopRuleValues.LegacyMoves) || s.pink < 0 || s.yellow < 0) return false;
            foreach (int c in s.grid) if (c < 0 || c >= (s.tileColors > 0 ? s.tileColors : BytePopRuleValues.LegacyColors)) return false;
            return s.completed == (IsWon(s) || s.moves == 0);
        }
    }
}
