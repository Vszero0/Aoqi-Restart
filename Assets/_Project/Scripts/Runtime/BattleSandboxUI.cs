using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleSandboxUI
    {
        static readonly string[] Codes = { "P", "M", "G", "C", "E", "H" };
        static readonly string[] Names = { "物攻阵", "魔攻阵", "格挡阵", "暴击阵", "闪避阵", "命中阵" };
        readonly RuleSet rules = RuleSetFactory.CreateFiveKingsV1();
        readonly UnitCatalog catalog = ExternalAssetProvider.ReadCatalog();
        readonly int[] roster;
        readonly int[][] teams = new int[2][];
        readonly int[] formations = new int[2];
        readonly Text[] formationLabels = new Text[2];
        readonly Queue<string> lines = new Queue<string>();
        readonly ExternalAssetProvider assets;
        readonly BattleStageView stage;
        readonly AudioSource music, effects;
        readonly InputField seed;
        readonly Text pause, speed, bgm, report, fold;
        readonly Image drawer;
        BattlePlaybackController playback;
        BattleInput previous;
        int rate = 1;
        bool musicOn = true;

        internal BattleSandboxUI(Transform root, SandboxWidgets ui, ExternalAssetProvider assets, AudioSource music, AudioSource effects)
        {
            this.assets = assets;
            this.music = music;
            this.effects = effects;
            music.loop = true;
            music.volume = .32f;
            effects.volume = .65f;
            roster = catalog.Keys.OrderBy(id => id).ToArray();
            stage = new BattleStageView(root, ui, assets);
            var bar = ui.Panel(root, SandboxWidgets.Ink, 0, 466, 1920, 148).transform;
            Text Control(string title, int center, int row, int width, Action action, bool accent = false) =>
                ui.Button(bar, title, center, row, width, () => { Sound("confirm"); action(); }, accent);
            ui.Label(bar, "五王时代   /   对战沙盒", -792, 32, 306, 50, 26).color = SandboxWidgets.Gold;
            Control("五王队 vs 梦之队混编", -465, 32, 314, () => Preset(0));
            Control("五王队 vs 黄金圣龙", -146, 32, 300, () => Preset(1));
            Control("神盾阿瑞斯 vs 碎空终结者", 194, 32, 356, () => Preset(2));
            formationLabels[0] = Control("", 518, 32, 266, () => Rotate(0));
            formationLabels[1] = Control("", 796, 32, 266, () => Rotate(1));
            ui.Label(bar, "种子", -899, -31, 82, 48, 23);
            var box = ui.Panel(bar, new Color(.035f,.115f,.21f), -750, -31, 198, 48);
            box.raycastTarget = true;
            seed = box.gameObject.AddComponent<InputField>();
            seed.targetGraphic = box;
            seed.textComponent = ui.Label(box.transform, "", 0, 0, 184, 46, 23);
            seed.onValidateInput = (text, position, digit) => digit >= '0' && digit <= '9' ? digit : '\0';
            seed.characterLimit = 10;
            seed.text = "2013";
            Control("随机种子", -562, -31, 154, () => seed.text = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0).ToString());
            Control("返回布阵", -388, -31, 170, Prepare);
            Control("开始战斗", -188, -31, 206, () => Start(false), true);
            pause = Control("暂停", 9, -31, 164, () => { if (playback != null && !playback.Finished) playback.Toggle(); });
            Control("单步", 182, -31, 158, () =>
            {
                if (playback == null || playback.Finished) Start(true);
                else playback.Step();
            });
            speed = Control("倍速  1x", 352, -31, 158, () =>
            {
                rate = rate == 4 ? 1 : rate * 2;
                speed.text = $"倍速  {rate}x";
            });
            Control("同种子重播", 568, -31, 250, Replay);
            bgm = Control("BGM  开", 817, -31, 224, () =>
            {
                musicOn = !musicOn;
                music.mute = !musicOn;
                bgm.text = musicOn ? "BGM  开" : "BGM  关";
            });
            drawer = ui.Panel(root, SandboxWidgets.Ink, 0, -473, 1920, 134);
            report = ui.Label(drawer.transform, "", 80, 0, 1660, 132, 22);
            report.alignment = TextAnchor.MiddleLeft;
            fold = ui.Button(root, "收起战报", -852, -474, 154, () =>
            {
                drawer.gameObject.SetActive(!drawer.gameObject.activeSelf);
                fold.text = drawer.gameObject.activeSelf ? "收起战报" : "展开战报";
            });
            SetTeams(0);
            Start(false);
        }

        void Preset(int index)
        {
            SetTeams(index);
            Prepare();
        }

        void SetTeams(int index)
        {
            teams[0] = index == 2 ? new[] { 1004,0,0,0,0 } : new[] { 1004,1005,1003,1002,1001 };
            teams[1] = index == 0 ? new[] { 1008,1007,1006,1009,1010 } : new[] { index == 1 ? 9001 : 9002,0,0,0,0 };
            formations[0] = index == 2 ? 2 : 1;
            formations[1] = 0;
        }

        void Rotate(int team)
        {
            formations[team] = (formations[team] + 1) % Codes.Length;
            Prepare();
        }

        void Cycle(Side side, int slot)
        {
            var members = teams[(int)side];
            int next = Array.IndexOf(roster, members[slot - 1]) + 1;
            members[slot - 1] = next == roster.Length && members.Count(id => id != 0) > 1 ? 0 : roster[next % roster.Length];
            Sound("confirm");
            Prepare();
        }

        BattleInput Input(uint value)
        {
            TeamSpec Team(int team) => new TeamSpec(Codes[formations[team]], teams[team]
                .Select((id, index) => new UnitSpec(index + 1, id)).Where(member => member.UnitId != 0).ToArray());
            return new BattleInput(Team(0), Team(1), rules, catalog, value);
        }

        void UpdateFormations()
        {
            for (int team = 0; team < 2; team++)
            {
                int index = formations[team];
                var bonus = rules.Formations[Codes[index]].BonusBP;
                formationLabels[team].text = $"{(Side)team}   {Names[index]}  +{bonus / 100}%";
                formationLabels[team].color = BattleStageView.TeamColor((Side)team);
            }
        }

        void Prepare()
        {
            playback = null;
            UpdateFormations();
            var opening = (Opening)new BattleEngine(Input(0)).Start()[0].Payload;
            stage.Show(opening, rules, catalog, Cycle);
            lines.Clear();
            Log("点击阵位循环换宠，序号为出手顺序。头像旁数字为生命 / 气势，气势满 100 释放超杀。");
        }

        void Start(bool single)
        {
            UpdateFormations();
            if (!uint.TryParse(seed.text, out uint value))
            {
                seed.text = "2013";
                value = 2013;
            }
            previous = Input(value);
            lines.Clear();
            playback = new BattlePlaybackController(previous, stage, Log, Sound);
            if (single) playback.Step();
        }

        void Replay()
        {
            void Restore(int team, TeamSpec spec)
            {
                formations[team] = Array.IndexOf(Codes, spec.Formation);
                teams[team] = new int[5];
                foreach (var member in spec.Members) teams[team][member.Slot - 1] = member.UnitId;
            }
            Restore(0, previous.TeamA);
            Restore(1, previous.TeamB);
            seed.text = previous.Seed.ToString();
            Start(false);
        }

        void Sound(string key)
        {
            var clip = assets.Sound(key);
            if (clip) effects.PlayOneShot(clip);
        }

        void Log(string line)
        {
            lines.Enqueue(line);
            while (lines.Count > 4) lines.Dequeue();
            report.text = string.Join("\n", lines);
        }

        internal void Tick(float delta)
        {
            if (!music.clip && assets.Sound("battle"))
            {
                music.clip = assets.Sound("battle");
                music.Play();
            }
            if (playback == null) stage.Tick(delta);
            else playback.Tick(Mathf.Min(delta, .1f) * rate);
            pause.text = playback != null && playback.Paused ? "继续" : "暂停";
        }
    }
}
