using System;

namespace BytePop
{
    /// <summary>Puzzle tuning. Coins, hammers and rewards live in AGS, not here.</summary>
    [Serializable]
    public sealed class BytePopRuleValues
    {
        public const int LegacyLevel = 12, LegacyMoves = 20, LegacyTarget = 7, LegacyColors = 5;
        public int startingLevel = 1, moves = LegacyMoves, pinkTarget = LegacyTarget, yellowTarget = LegacyTarget;
        public int tileColors = LegacyColors;
        public int[] pinkSeedCells = { 8, 9, 10 };
        public int[] yellowSeedCells = { 30, 31, 32 };
        // Gold Bytes: a collectible overlay on any colour. One tap collects it without using a move.
        public int initialGoldBytes = 2, maxGoldBytes = 3;
        // Chance (0 to 1) of one more Gold Byte after an ordinary, non-hammer pop.
        public float goldSpawnChance = .3f;
        // How long the level-complete screen waits for AGS to confirm the level reward.
        public float rewardRevealSeconds = 12;
        // How often the open tab re-reads its AGS data. 0 turns the repeat off; 1 to 4 count as 5.
        public float refreshSeconds = 30;
    }
}
