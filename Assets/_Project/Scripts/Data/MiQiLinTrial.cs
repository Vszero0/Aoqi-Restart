using System;
using System.Collections.Generic;
using static Aoqi.Data.ChallengeCoreService;

namespace Aoqi.Data
{
    public static partial class ChallengeCoreService
    {
        public const int MiQiLinWinsRequired = 3;
        public const string MiQiLinEgg = "miqilin_egg";
        internal const string MiQiLinWinsKey = "miqilin_clears";
        public static int MiQiLinWins(PlayerSaveProfile save) => ReadExtInt(save, MiQiLinWinsKey, MiQiLinWinsRequired);

        // MiQiLinGameManager.getScoreNeed uses cumulative probability thresholds.
        public static (int apples, int bananas, int smallDurians, int watermelons) MiQiLinTarget(int roll) => roll switch
        {
            < 0 or >= 100 => throw new ArgumentOutOfRangeException(nameof(roll)),
            < 30 => (7, 7, 8, 2),
            < 55 => (9, 8, 10, 3),
            < 75 => (7, 11, 12, 3),
            < 90 => (8, 10, 10, 4),
            _ => (12, 12, 14, 4)
        };
    }

    // MQLGamePanel uses six lanes and a 500 ms spawn timer. Coordinates are in Flash stage units.
    public sealed class MiQiLinTrial
    {
        public const int FramesPerSecond = 24;
        public enum Kind { Apple, Banana, BigDurian, SmallDurian, Watermelon }
        public sealed class Fruit
        {
            public Kind Type { get; }
            public int Lane { get; }
            public double X { get; }
            public double Y { get; private set; }
            public int Hp { get; internal set; }
            internal double Speed;

            internal Fruit(Kind type, int lane, double x, double y = 70, double speed = 0)
            {
                Type = type;
                Lane = lane;
                X = x;
                Y = y;
                Speed = speed;
                Hp = type == Kind.Watermelon ? 4 : 1;
            }

            internal void Move()
            {
                Y += Speed;
                Speed += Type == Kind.Apple ? .3 : .2;
                if (Y > 470) { Y = 470; Speed = -Math.Abs(Speed); }
                if (Y < 70) { Y = 70; Speed = 0; }
            }
        }

        public sealed class Fork
        {
            public double X { get; internal set; }
            public double Y { get; internal set; }
        }

        readonly PlayerSaveProfile save;
        readonly Random rng;
        readonly int winsAtStart;
        readonly int[] lanes = new int[6];
        readonly List<Fruit> fruits = new(12);
        readonly List<Fork> forks = new();
        int frame, hurtFrame = -FramesPerSecond;
        bool fire;

        public IReadOnlyList<Fruit> Fruits => fruits;
        public IReadOnlyList<Fork> Forks => forks;
        public (int apples, int bananas, int smallDurians, int watermelons) Goal { get; }
        public (int apples, int bananas, int smallDurians, int watermelons) Score { get; private set; }
        public int SecondsLeft => 60 - frame / FramesPerSecond;
        public int Lives { get; private set; } = 3;
        public bool Hurt => (frame - hurtFrame) * 10 < 3 * FramesPerSecond;
        public bool Protected => frame - hurtFrame < FramesPerSecond;
        public bool Won => Score == Goal;
        public bool Finished { get; private set; }
        public bool Paused { get; private set; }
        public double PetX { get; private set; }

        public MiQiLinTrial(PlayerSaveProfile save, int seed, double initialX)
        {
            this.save = save ?? throw new ArgumentNullException(nameof(save));
            winsAtStart = MiQiLinWins(save);
            rng = new Random(seed);
            Goal = MiQiLinTarget(rng.Next(100));
            PetX = initialX;
        }

        public void SetPaused(bool paused)
        {
            if (Finished) return;
            Paused = paused;
            fire = false;
        }

        public void Aim(double x, bool clicked)
        {
            if (Finished || Paused) return;
            PetX = Math.Clamp(x, 10, 950);
            fire |= clicked;
        }

        void Spawn()
        {
            int lane = Array.IndexOf(lanes, 0);
            if (lane < 0) return;
            var type = rng.Next(100) switch
            {
                < 30 => Kind.Apple, < 60 => Kind.Banana, < 80 => Kind.BigDurian, _ => Kind.Watermelon
            };
            lanes[lane] = 1;
            fruits.Add(new Fruit(type, lane, 50 + (lane + rng.NextDouble()) * 860 / lanes.Length));
        }

        void DestroyFruit(Fruit fruit)
        {
            if (fruit.Type == Kind.BigDurian)
            {
                lanes[fruit.Lane] = 2;
                fruits.Add(new Fruit(Kind.SmallDurian, fruit.Lane, fruit.X - 40, fruit.Y, fruit.Speed));
                fruits.Add(new Fruit(Kind.SmallDurian, fruit.Lane, fruit.X + 40, fruit.Y, fruit.Speed));
                return;
            }
            lanes[fruit.Lane]--;
            var score = Score;
            switch (fruit.Type)
            {
                case Kind.Apple: score.apples = Math.Min(Goal.apples, score.apples + 1); break;
                case Kind.Banana: score.bananas = Math.Min(Goal.bananas, score.bananas + 1); break;
                case Kind.SmallDurian: score.smallDurians = Math.Min(Goal.smallDurians, score.smallDurians + 1); break;
                case Kind.Watermelon: score.watermelons = Math.Min(Goal.watermelons, score.watermelons + 1); break;
            }
            Score = score;
        }

        // The caller supplies the actual spHitArea intersections and the pet's registered Y.
        public void Step(double petY, Func<Fruit, Fork, bool> forkHits, Func<Fruit, bool> petHits)
        {
            if (Finished || Paused) return;
            foreach (var fruit in fruits) fruit.Move();
            foreach (var fork in forks) fork.Y -= 20;
            forks.RemoveAll(f => f.Y < -1000);
            int count = fruits.Count;
            for (int i = 0; i < count; i++)
            {
                var fruit = fruits[i];
                for (int j = 0; j < forks.Count; j++)
                {
                    if (!forkHits(fruit, forks[j])) continue;
                    forks.RemoveAt(j);
                    if (--fruit.Hp == 0) DestroyFruit(fruit);
                    break;
                }
                if (Won) break;
                if (!Protected && petHits(fruit))
                {
                    hurtFrame = frame;
                    if (--Lives == 0) break;
                }
            }
            fruits.RemoveAll(f => f.Hp == 0);
            if (Won || Lives == 0) { Finished = true; return; }
            if (frame % (FramesPerSecond / 2) == 0) Spawn();
            if (fire) forks.Add(new Fork { X = PetX, Y = petY });
            fire = false;
            frame++;
            if (SecondsLeft == 0) Finished = true;
        }

        public bool Finish()
        {
            Finished = true;
            Paused = false;
            if (!Won || winsAtStart >= MiQiLinWinsRequired || winsAtStart != MiQiLinWins(save)) return false;
            save.ExtData ??= new Dictionary<string, string>();
            save.ExtData[MiQiLinWinsKey] = (winsAtStart + 1).ToString();
            if (winsAtStart + 1 == MiQiLinWinsRequired && !save.HasClaimedReward(MiQiLinEgg))
            {
                save.AddItem(MiQiLinEgg, 1);
                save.ClaimedRewardFlags.Add(MiQiLinEgg);
                save.MarkChallengeCleared("miqilin");
            }
            return true;
        }
    }

    public sealed partial class PetCultivationServiceV1
    {
        public OwnedPetInstance HatchMiQiLin()
        {
            const string hatched = "miqilin_hatched_252";
            if (!save.HasClaimedReward(MiQiLinEgg) || save.GetItemCount(MiQiLinEgg) <= 0 ||
                save.HasClaimedReward(hatched)) return null;
            var pet = AcquirePet(252, PetSourceV1.UniqueFirstClear, 1);
            if (pet == null) return null;
            save.AddItem(MiQiLinEgg, -1);
            save.RecordCollectedUnit(252);
            save.ClaimedRewardFlags.Add(hatched);
            return pet;
        }
    }
}
