using System;
using System.Collections.Generic;
using static Aoqi.Data.ChallengeCoreService;

namespace Aoqi.Data
{
    public static partial class ChallengeCoreService
    {
        public const int WuYueHitsRequired = 200;
        public const int WuYuePointsPerHit = 10;
        internal const string WuYueHitsKey = "wuyuetian_gain_hits";
        internal const string WuYueTrainKey = "wuyuetian_train_hits";
        public const string WuYueClaim = "wuyuetian_claim_365";
        public static int WuYueHits(PlayerSaveProfile save) => ReadExtInt(save, WuYueHitsKey, WuYueHitsRequired);
        public static int WuYueTrainingHits(PlayerSaveProfile save) => ReadExtInt(save, WuYueTrainKey, WuYueHitsRequired);

        public static OwnedPetInstance WuYueFollower(PlayerSaveProfile save)
        {
            var pet = save?.FindPet(save.Paperdoll?.FollowPetInstanceId);
            return pet != null && pet.StorageZone != PetStorageZone.Released && XiaoNuoPartnerIndex(pet.UnitId) == 1
                ? pet : null;
        }
    }

    // GameView + LetterManager in the supplied wuyuetian logic SWF. Step at the scene clock.
    public sealed class WuYueTrial
    {
        public const int FramesPerSecond = 25;
        const string Keys = "ASDFJKL";
        public sealed class Letter
        {
            public char Key { get; internal set; }
            public int X { get; internal set; }
            public int Y { get; internal set; }
            public int FadeFrames { get; internal set; }
            internal int Speed;
        }

        readonly PlayerSaveProfile save;
        readonly int initialHits;
        readonly OwnedPetInstance trainee;
        public bool Training => trainee != null;
        bool settled;
        readonly Random rng;
        readonly List<Letter> letters = new(20);
        readonly Stack<Letter> pool = new(20);
        readonly int[] lanes = new int[6];
        int frame;
        bool keyHeld;

        public IReadOnlyList<Letter> Letters => letters;
        public int SecondsLeft => 60 - frame / FramesPerSecond;
        public int Hits { get; private set; }
        public int PlayerOffsetX => Hits * 3;
        public bool Won => Hits == WuYueHitsRequired;
        public bool Finished { get; private set; }
        public bool Paused { get; private set; }

        public WuYueTrial(PlayerSaveProfile save, int seed, bool training = false)
        {
            this.save = save ?? throw new ArgumentNullException(nameof(save));
            if (training)
            {
                trainee = WuYueFollower(save);
                if (!save.HasClaimedReward(WuYueClaim) || trainee == null || trainee.Level >= 100)
                    throw new InvalidOperationException("修炼需要未满级的武艺或武月天跟随。");
            }
            Hits = initialHits = Training ? WuYueTrainingHits(save) : WuYueHits(save);
            Finished = Won;
            rng = new Random(seed);
            // getRandomSpeed returns int. Flash truncates the nine offsets to three groups.
            for (int i = 0; i < 20; i++) pool.Push(new Letter { Speed = 5 + rng.Next(9) / 3 });
            if (!Finished) Spawn();
        }

        void Spawn()
        {
            int count = SecondsLeft is > 20 and <= 40 ? 4 : 3;
            if (pool.Count < count) return;
            int origin = rng.Next(2) == 0 ? 60 : 160;
            for (int i = 0; i < lanes.Length; i++) lanes[i] = i;
            for (int i = 0; i < count; i++)
            {
                int j = rng.Next(i, lanes.Length);
                (lanes[i], lanes[j]) = (lanes[j], lanes[i]);
                var letter = pool.Pop();
                letter.X = origin + lanes[i] * 120;
                letter.Y = 0;
                letter.Key = Keys[rng.Next(Keys.Length)];
                letters.Add(letter);
            }
        }

        public void Step()
        {
            if (Paused || Finished) return;
            for (int i = letters.Count - 1; i >= 0; i--)
            {
                var letter = letters[i];
                if (letter.FadeFrames > 0)
                {
                    if (--letter.FadeFrames != 0) continue;
                    letters.RemoveAt(i);
                    pool.Push(letter);
                }
                else if (letter.Y >= 506) letter.FadeFrames = 5;
                else letter.Y = Math.Min(506, letter.Y + letter.Speed);
            }
            frame++;
            if (SecondsLeft == 0) Finished = true;
            else if (frame % (2 * FramesPerSecond) == 0) Spawn();
        }

        // A keydown clears only the oldest matching letter. Key repeat is ignored until keyup.
        public Letter KeyDown(char key)
        {
            if (Paused || Finished || keyHeld) return null;
            keyHeld = true;
            key = char.ToUpperInvariant(key);
            foreach (var letter in letters)
            {
                if (letter.FadeFrames != 0 || letter.Key != key) continue;
                letter.FadeFrames = 5;
                Hits++;
                Finished = Won;
                return letter;
            }
            return null;
        }

        public void KeyUp() => keyHeld = false;
        public void SetPaused(bool paused)
        {
            if (Finished) return;
            Paused = paused;
            keyHeld = false;
        }

        // Both a confirmed exit and timeout report earned hits. Reject stale callbacks after re-entry.
        public bool Finish()
        {
            Finished = true;
            Paused = false;
            if (settled || Hits <= initialHits || (Training ? WuYueTrainingHits(save) : WuYueHits(save)) != initialHits)
                return false;
            if (Training && WuYueFollower(save) != trainee) return false;
            settled = true;
            save.ExtData ??= new Dictionary<string, string>();
            save.ExtData[Training ? WuYueTrainKey : WuYueHitsKey] = Hits.ToString();
            return true;
        }
    }

    public sealed partial class PetCultivationServiceV1
    {
        public OwnedPetInstance ClaimWuYi()
        {
            if (WuYueHits(save) < WuYueHitsRequired || save.HasClaimedReward(WuYueClaim)) return null;
            var pet = AcquirePet(365, PetSourceV1.UniqueFirstClear, 10);
            if (pet == null) return null;
            save.RecordCollectedUnit(365);
            save.ClaimedRewardFlags.Add(WuYueClaim);
            save.MarkChallengeCleared("wuyuetian");
            return pet;
        }

        public OwnedPetInstance CompleteWuYueTraining()
        {
            var pet = WuYueFollower(save);
            if (!save.HasClaimedReward(WuYueClaim) || WuYueTrainingHits(save) < WuYueHitsRequired ||
                pet == null || pet.Level >= 100 || !Grow(pet, Math.Min(100, pet.Level + 10), 0, false)) return null;
            save.ExtData.Remove(WuYueTrainKey);
            return pet;
        }
    }
}
