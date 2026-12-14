using System;
using System.Collections;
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
        readonly UnitCatalog catalog;
        readonly MonoBehaviour host;
        readonly Text diagnostic, loadingText;
        readonly Image loading, progress;
        float canvasWidth, sampleTime;
        int sampleFrames;
        bool busy, wasPaused;
        string failure;
        readonly int[] roster;
        readonly int[][] teams = new int[2][];
        readonly int[] formations = new int[2];
        readonly Text[] formationLabels = new Text[2];
        readonly Queue<string> lines = new Queue<string>();
        readonly ExternalAssetProvider assets;
        readonly BattleStageView stage;
        readonly AudioSource music, effects;
        readonly InputField seed;
        readonly Text pause, speed, bgm, sfx, report, fold, logTab;
        readonly Image drawer, logBg;
        static readonly string[] Presets = { "五王队 vs 梦之队混编", "五王队 vs 黄金圣龙", "神盾阿瑞斯 vs 碎空终结者" };
        readonly RectTransform canvas, tools;
        readonly Text preset;
        int presetIndex, previousPreset;
        bool expanded = true;
        BattlePlaybackController playback;
        BattleInput previous;
        int rate = 1;
        bool musicOn = true, sfxOn = true;

        internal BattleSandboxUI(MonoBehaviour host, Transform root, SandboxWidgets ui, ExternalAssetProvider assets, AudioSource music, AudioSource effects)
        {
            this.host = host;
            catalog = assets.LoadCatalog();
            this.assets = assets;
            this.music = music;
            this.effects = effects;
            music.loop = true;
            music.volume = .32f;
            effects.volume = .65f;
            roster = catalog.Keys.OrderBy(id => id).ToArray();
            stage = new BattleStageView(root, ui, assets);
            canvas = (RectTransform)root;
            var bar = ui.Panel(root, new Color(.02f,.055f,.12f,.84f), 0, -18, 0, 36).rectTransform;
            bar.GetComponent<Image>().raycastTarget = true;
            bar.anchorMin = Vector2.up;
            bar.anchorMax = Vector2.one;
            tools = ui.Box(bar, "Tools", 0, 0, 960, 36);
            float left = -476;
            Text Control(string title, int width, Action action, bool accent = false)
            {
                var label = ui.Button(tools, title, left + width / 2f, 0, width, () =>
                {
                    if (busy) return;
                    try { Sound("confirm"); action(); }
                    catch (Exception error) { Debug.LogException(error); ShowError(error); }
                }, accent);
                left += width + 3;
                return label;
            }
            preset = Control("", 174, () => Preset((presetIndex + 1) % Presets.Length));
            formationLabels[0] = Control("", 86, () => Rotate(0));
            formationLabels[1] = Control("", 86, () => Rotate(1));
            ui.Label(tools, "种子", left + 14, 0, 28, 26, 12);
            var box = ui.Panel(tools, new Color(.035f,.115f,.21f), left + 64, 0, 68, 27);
            left += 102;
            box.raycastTarget = true;
            seed = box.gameObject.AddComponent<InputField>();
            seed.targetGraphic = box;
            seed.textComponent = ui.Label(box.transform, "", 0, 0, 64, 26, 12);
            seed.onValidateInput = (text, position, digit) => digit >= '0' && digit <= '9' ? digit : '\0';
            seed.characterLimit = 10;
            seed.text = "2013";
            Control("布阵", 46, Prepare);
            Control("开战", 52, () => Start(false), true);
            pause = Control("暂停", 46, () => { if (playback != null && !playback.Finished) playback.Toggle(); });
            Control("单步", 46, () =>
            {
                if (playback == null || playback.Finished) Start(true);
                else playback.Step();
            });
            speed = Control("1x", 36, () =>
            {
                rate = rate == 4 ? 1 : rate * 2;
                speed.text = $"{rate}x";
            });
            Control("重播", 46, Replay);
            bgm = Control("BGM 开", 54, () =>
            {
                musicOn = !musicOn;
                music.mute = !musicOn;
                bgm.text = musicOn ? "BGM 开" : "BGM 关";
            });
            sfx = Control("音效 开", 54, () =>
            {
                sfxOn = !sfxOn;
                effects.mute = !sfxOn;
                sfx.text = sfxOn ? "音效 开" : "音效 关";
            });
            // Official Flash bottom-center translucent dark-brown/gold battle log box with top orange toggle arrow!
            drawer = ui.Panel(root, new Color(.14f, .09f, .06f, .86f), 0, 2, 360, 82);
            drawer.raycastTarget = true;
            drawer.rectTransform.anchorMin = drawer.rectTransform.anchorMax = drawer.rectTransform.pivot = new Vector2(.5f, 0);
            drawer.gameObject.AddComponent<Canvas>();
            drawer.gameObject.AddComponent<GraphicRaycaster>();
            logBg = ui.Panel(drawer.transform, Color.white, 0, 0, 0, 0);
            logBg.rectTransform.anchorMin = Vector2.zero;
            logBg.rectTransform.anchorMax = Vector2.one;
            logBg.enabled = false;
            var border = ui.Panel(drawer.transform, new Color(.94f, .71f, .24f, .85f), 0, 0, 0, 2);
            border.rectTransform.anchorMin = Vector2.up;
            border.rectTransform.anchorMax = Vector2.one;
            var tabImg = ui.Panel(drawer.transform, new Color(.14f, .09f, .06f, .92f), 0, 9, 44, 16);
            tabImg.rectTransform.anchorMin = tabImg.rectTransform.anchorMax = new Vector2(.5f, 1f);
            tabImg.raycastTarget = true;
            var tabBtn = tabImg.gameObject.AddComponent<Button>();
            tabBtn.targetGraphic = tabImg;
            logTab = ui.Label(tabImg.transform, "▼", 0, 0, 44, 16, 11);
            logTab.color = new Color(1f, .72f, .22f);
            report = ui.Label(drawer.transform, "", 0, 0, -20, -10, 11);
            report.rectTransform.anchorMin = Vector2.zero;
            report.rectTransform.anchorMax = Vector2.one;
            report.supportRichText = true;
            report.lineSpacing = 1.15f;
            report.verticalOverflow = VerticalWrapMode.Truncate;
            report.alignment = TextAnchor.LowerLeft;
            void ToggleLog()
            {
                expanded = !expanded;
                fold.text = expanded ? "战报 ▾" : "战报 ▴";
                logTab.text = expanded ? "▼" : "▲";
                drawer.rectTransform.sizeDelta = new Vector2(360, expanded ? 82 : 4);
                report.enabled = expanded;
                if (logBg.sprite) logBg.enabled = expanded;
                UpdateReport();
            }
            tabBtn.onClick.AddListener(() => { if (!busy) { Sound("confirm"); ToggleLog(); } });
            fold = Control("战报 ▾", 50, ToggleLog);
            var strip = ui.Panel(root, new Color(.02f,.055f,.12f,.72f), 8, -41, 414, 21).rectTransform;
            strip.anchorMin = strip.anchorMax = strip.pivot = Vector2.up;
            strip.gameObject.AddComponent<Canvas>();
            diagnostic = ui.Label(strip, assets.LoadedPacks, 0, 0, 398, 19, 11);
            diagnostic.alignment = TextAnchor.MiddleLeft;
            if (!assets.HasBasePack)
            {
                var notice = ui.Label(root, "未检测到 ExternalData/packs/base，当前为占位模式", 8, -66, 360, 20, 12);
                notice.rectTransform.anchorMin = notice.rectTransform.anchorMax = notice.rectTransform.pivot = Vector2.up;
                notice.alignment = TextAnchor.MiddleLeft;
                notice.color = SandboxWidgets.Gold;
            }
            loading = ui.Panel(root, SandboxWidgets.Ink, 0, 0, 0, 0);
            loading.raycastTarget = true;
            loading.rectTransform.anchorMin = Vector2.zero;
            loading.rectTransform.anchorMax = Vector2.one;
            loadingText = ui.Label(loading.transform, "", 0, 18, 360, 30, 16);
            var track = ui.Panel(loading.transform, Color.black, 0, -12, 320, 7);
            progress = ui.Panel(track.transform, SandboxWidgets.Gold, -160, 0, 320, 7);
            progress.rectTransform.pivot = new Vector2(0, .5f);
            loading.gameObject.SetActive(false);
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
            presetIndex = index;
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
            preset.text = "切换 · " + Presets[presetIndex];
            for (int team = 0; team < 2; team++)
            {
                int index = formations[team];
                var bonus = rules.Formations[Codes[index]].BonusBP;
                formationLabels[team].text = $"{(Side)team}·{Names[index]} +{bonus / 100}%";
                formationLabels[team].color = BattleStageView.TeamColor((Side)team);
            }
        }

        void Prepare()
        {
            UpdateFormations();
            var input = Input(0);
            WithAssets(input, () =>
            {
                var opening = (Opening)new BattleEngine(input).Start()[0].Payload;
                stage.Show(opening, rules, catalog, Cycle);
                Log("点击亮格循环换宠，序号为出手顺序。气势满 100 时燃起光环，下次行动释放超杀。");
            });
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
            previousPreset = presetIndex;
            WithAssets(previous, () =>
            {
                playback = new BattlePlaybackController(previous, stage, Log, Sound);
                if (single) playback.Step();
            });
        }

        void WithAssets(BattleInput input, Action begin)
        {
            playback = null;
            failure = null;
            lines.Clear();
            var ids = new HashSet<int>(input.TeamA.Members.Concat(input.TeamB.Members).Select(member => member.UnitId));
            stage.Clear();
            assets.UnloadUnusedUnits(ids);
            if (assets.Ready(ids)) begin();
            else host.StartCoroutine(Load(ids, begin));
        }

        void Progress(float amount, string message)
        {
            loadingText.text = message;
            progress.rectTransform.localScale = new Vector3(amount, 1, 1);
        }

        IEnumerator Load(HashSet<int> ids, Action begin)
        {
            busy = true;
            Progress(0, $"正在预载精灵合图 0/{ids.Count}...");
            loading.gameObject.SetActive(true);
            yield return null;
            var loader = assets.PreloadBattle(ids, Progress);
            using var scope = loader as IDisposable;
            while (true)
            {
                try
                {
                    if (!loader.MoveNext())
                    {
                        busy = false;
                        loading.gameObject.SetActive(false);
                        var logSprite = assets.Hud("flash_log_box");
                        if (logSprite && !logBg.sprite)
                        {
                            logBg.sprite = logSprite;
                            logBg.color = new Color(1, 1, 1, .92f);
                            logBg.enabled = expanded;
                            drawer.color = Color.clear;
                        }
                        begin();
                        yield break;
                    }
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    ShowError(error);
                    yield break;
                }
                yield return loader.Current;
            }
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
            presetIndex = previousPreset;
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
            while (lines.Count > 5) lines.Dequeue();
            UpdateReport();
        }

        void UpdateReport() => report.text = expanded ? string.Join("\n", lines) : "";

        internal void ShowError(Exception error)
        {
            busy = false;
            loading.gameObject.SetActive(false);
            failure = error.GetType().Name + ": " + error.Message;
            diagnostic.color = new Color(1,.35f,.32f);
            diagnostic.text = failure;
        }

        void Diagnostics(float delta)
        {
            sampleTime += delta;
            sampleFrames++;
            if (sampleTime < .25f) return;
            string error = failure ?? assets.Error;
            diagnostic.color = error == null ? Color.white : new Color(1,.35f,.32f);
            string phase = busy ? "预载中" : playback?.CurrentPhase ?? "布阵";
            diagnostic.text = error ?? $"FPS: {sampleFrames / sampleTime:0}  |  显存: {assets.TotalVramBytes / 1048576f:0} MB  |  事件: {playback?.Cursor ?? 0}/{playback?.EventCount ?? 0}  |  R{playback?.CurrentRound ?? 0}  |  {phase}  {assets.LoadedPacks}";
            sampleTime = 0;
            sampleFrames = 0;
        }

        internal void Tick(float delta)
        {
            float width = canvas.rect.width;
            if (canvasWidth != width)
            {
                canvasWidth = width;
                tools.localScale = Vector3.one * Mathf.Min(1, width / 960);
            }
            stage.Layout();
            Diagnostics(delta);
            if (busy || failure != null) return;
            if (!music.clip && assets.Sound("battle"))
            {
                music.clip = assets.Sound("battle");
                music.Play();
            }
            if (playback == null)
            {
                if (UnityEngine.Input.GetMouseButtonDown(0) && stage.TryClickCell(UnityEngine.Input.mousePosition)) return;
                stage.Tick(delta);
            }
            else playback.Tick(delta, rate);
            bool paused = playback?.Paused == true;
            if (paused == wasPaused) return;
            wasPaused = paused;
            pause.text = paused ? "继续" : "暂停";
        }
    }
}
