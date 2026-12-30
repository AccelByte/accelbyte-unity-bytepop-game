using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
namespace BytePop.Tests
{
    public sealed class BytePopGameTests
    {
        private BytePopGame game;
        // Gold Bytes have their own tests (GoldBytesTests); these keep the original board rules.
        [SetUp] public void Setup() { game=new BytePopGame(seed:42,rules:new BytePopRuleValues{initialGoldBytes=0,goldSpawnChance=0}); }
        private void Fill(int color=0) { for(int i=0;i<49;i++){game.State.grid[i]=color;game.State.goldBytes[i]=false;} }
        [Test]
        public void ConfirmedHammerCompletesLevelWithoutUsingAMove()
        {
            game.State.pink=6;
            game.State.yellow=7;
            game.State.grid[0]=1;
            int moves=game.State.moves;
            var result=game.Tap(0,true);
            Assert.That(result.Won,Is.True);
            Assert.That(game.State.moves,Is.EqualTo(moves));
        }
        [Test] public void InitialStateMatchesPrototype()
        {
            var s=game.State;
            Assert.That(s.level,Is.EqualTo(1));Assert.That(s.moves,Is.EqualTo(20));
            foreach(int i in new[]{8,9,10})Assert.That(s.grid[i],Is.EqualTo(1));
            foreach(int i in new[]{30,31,32})Assert.That(s.grid[i],Is.EqualTo(2));
            Assert.That(BytePopGame.IsValid(s),Is.True);
        }
        [Test] public void GroupIsOrthogonalAndDoesNotWrapRows()
        {
            Fill();game.State.grid[6]=game.State.grid[7]=game.State.grid[12]=1;
            Assert.That(game.Group(6),Is.EquivalentTo(new[]{6}));
            Assert.That(game.Group(12),Is.EquivalentTo(new[]{12}));
        }
        [Test] public void InvalidTapsDoNotSpendMoves()
        {
            Fill();Assert.That(game.Tap(0,false).Accepted,Is.False);
            game.State.grid[0]=1;Assert.That(game.Tap(0,false).Accepted,Is.False);
            Assert.That(game.State.moves,Is.EqualTo(20));
        }
        [Test] public void OnlyPoppedCellsRefillWithoutGravity()
        {
            Fill();game.State.grid[8]=game.State.grid[9]=game.State.grid[15]=1;
            var before=(int[])game.State.grid.Clone();var r=game.Tap(8,false);
            Assert.That(r.Cells,Is.EquivalentTo(new[]{8,9,15}));
            Assert.That(game.State.pink,Is.EqualTo(3));Assert.That(game.State.moves,Is.EqualTo(19));
            for(int i=0;i<49;i++)if(!r.Cells.Contains(i))Assert.That(game.State.grid[i],Is.EqualTo(before[i]));
        }
        [Test] public void CompletedGoalCannotBePopped()
        {
            game.State.pink=7;game.State.grid[8]=game.State.grid[9]=1;
            Assert.That(game.Tap(8,false).Accepted,Is.False);Assert.That(game.Tap(8,true).Accepted,Is.False);
        }
        [Test] public void HammerCollectsSingleTileWithoutMove()
        {
            Fill();game.State.grid[0]=1;var r=game.Tap(0,true);
            Assert.That(r.Accepted,Is.True);Assert.That(r.Cells,Has.Length.EqualTo(1));
            Assert.That(game.State.pink,Is.EqualTo(1));Assert.That(game.State.moves,Is.EqualTo(20));
        }
        [Test] public void ShufflePreservesMultisetWhenRearrangementIsPossible()
        {
            Fill();game.State.grid[8]=game.State.grid[16]=1;
            var before=game.State.grid.OrderBy(x=>x).ToArray();Assert.That(game.Shuffle(),Is.True);
            Assert.That(game.State.grid.OrderBy(x=>x),Is.EqualTo(before));Assert.That(game.HasMatch(),Is.True);
            Assert.That(game.State.moves,Is.EqualTo(20));
        }
        [Test] public void ShuffleRecoversBoardWithoutEnoughGoalTiles()
        { Fill();Assert.That(game.Shuffle(),Is.True);Assert.That(game.HasMatch(),Is.True); }
        [Test] public void LastMoveWinBeatsLossAndEndsTheAttempt()
        {
            Fill();game.State.pink=7;game.State.yellow=5;game.State.moves=1;
            game.State.grid[0]=game.State.grid[1]=2;var r=game.Tap(0,false);
            Assert.That(r.Won,Is.True);Assert.That(r.Lost,Is.False);
            Assert.That(game.Tap(0,false).Accepted,Is.False);
        }
        [Test] public void LastMoveWithoutBothGoalsLoses()
        {
            Fill();game.State.moves=1;game.State.grid[0]=game.State.grid[1]=1;
            var r=game.Tap(0,false);Assert.That(r.Lost,Is.True);
        }
        [Test] public void RetryKeepsLevelAndResetsMoves()
        {
            game.State.moves=1;
            game.ResetAttempt();Assert.That(game.State.level,Is.EqualTo(1));Assert.That(game.State.moves,Is.EqualTo(20));
        }
        [Test] public void RejectsMalformedSave()
        {
            Assert.That(BytePopGame.IsValid(null),Is.False);
            game.State.grid[0]=9;Assert.That(BytePopGame.IsValid(game.State),Is.False);
        }
        [Test] public void SaveRestoresBoardEconomyAndUsesBackupWhenCorrupt()
        {
            string folder=Path.Combine(Path.GetTempPath(),"BytePopTests-"+Guid.NewGuid());
            try
            {
                var save=new LocalSave(Path.Combine(folder,"save.json"));
                Assert.That(save.Load(),Is.Null);Assert.That(save.Write(game.State),Is.True);
                var old=(int[])game.State.grid.Clone();
                game.Shuffle();game.State.moves=17;Assert.That(save.Write(game.State),Is.True);
                var loaded=save.Load();Assert.That(loaded.moves,Is.EqualTo(17));
                Assert.That(loaded.grid,Is.EqualTo(game.State.grid));
                File.WriteAllText(save.Path,"invalid-json");
                loaded=save.Load();Assert.That(loaded.moves,Is.EqualTo(20));Assert.That(loaded.grid,Is.EqualTo(old));
            }
            finally { if(Directory.Exists(folder))Directory.Delete(folder,true); }
        }
    }
}
