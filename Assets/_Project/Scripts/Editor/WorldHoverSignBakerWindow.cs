using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Aoqi.Editor
{
    /// <summary>
    /// 主城悬浮招牌（WorldHoverSign）文字贴图一键烘焙窗口。
    /// 复用 LocalAssets/work/bake_world_sign_label.py 的同一套字体、描边与 2x 输出参数。
    /// </summary>
    public sealed class WorldHoverSignBakerWindow : EditorWindow
    {
        const string OutputAssetDir = "Assets/_Project/ArtUI/WorldSigns";
        const string PythonScriptRelative = "LocalAssets/work/bake_world_sign_label.py";

        string labelText = "星神";
        string outputName = "";
        int displayWidth = 104;
        int displayHeight = 52;
        int fontSize = 140;
        int stroke = 12;
        Color fillColor = Color.white;
        Color strokeColor = new Color(10f / 255f, 42f / 255f, 102f / 255f, 1f);

        Texture2D preview;
        string previewAssetPath = "";
        string statusMessage = "";
        MessageType statusType = MessageType.None;
        Vector2 scroll;

        [MenuItem("Aoqi/UI/World Hover Sign 文字烘焙")]
        public static void Open()
        {
            var window = GetWindow<WorldHoverSignBakerWindow>();
            window.titleContent = new GUIContent("招牌文字烘焙");
            window.minSize = new Vector2(420, 440);
            window.Show();
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("WorldHoverSign 文字贴图", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "输入文字后点击烘焙，生成同款 2x 贴图（Noto Sans SC Bold + 深蓝描边）。\n" +
                "复制 WorldHoverSign.prefab，把 Label 的 Sprite 换成新贴图即可复用整套 UI 组合。",
                MessageType.Info);

            EditorGUILayout.Space(4);
            labelText = EditorGUILayout.TextField("文字", labelText);
            outputName = EditorGUILayout.TextField("输出文件名（留空自动）", outputName);

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("布局与字号（1x 显示尺寸 / 4x 烘焙参数）", EditorStyles.boldLabel);
            displayWidth = EditorGUILayout.IntField("显示宽度（1x）", displayWidth);
            displayHeight = EditorGUILayout.IntField("显示高度（1x）", displayHeight);
            fontSize = EditorGUILayout.IntField("字号（4x 基准）", fontSize);
            stroke = EditorGUILayout.IntField("描边宽度（4x）", stroke);
            fillColor = EditorGUILayout.ColorField("字面颜色", fillColor);
            strokeColor = EditorGUILayout.ColorField("描边颜色", strokeColor);

            EditorGUILayout.Space(6);
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(labelText)))
            {
                if (GUILayout.Button("一键烘焙并刷新", GUILayout.Height(34)))
                {
                    Bake();
                }
            }

            if (!string.IsNullOrEmpty(statusMessage))
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.HelpBox(statusMessage, statusType);
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("预览", EditorStyles.boldLabel);
            var previewRect = GUILayoutUtility.GetRect(208, 104, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(previewRect, new Color(0.10f, 0.18f, 0.32f, 1f));
            if (preview != null)
            {
                EditorGUI.DrawTextureTransparent(previewRect, preview, ScaleMode.ScaleToFit, 2f);
            }
            else
            {
                EditorGUI.LabelField(previewRect, "尚无预览", EditorStyles.centeredGreyMiniLabel);
            }

            if (!string.IsNullOrEmpty(previewAssetPath))
            {
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("当前贴图", previewAssetPath, EditorStyles.miniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("在 Project 中定位"))
                    {
                        var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(previewAssetPath);
                        if (asset != null)
                        {
                            Selection.activeObject = asset;
                            EditorGUIUtility.PingObject(asset);
                        }
                    }
                    if (GUILayout.Button("打开输出目录"))
                    {
                        EditorUtility.RevealInFinder(Path.Combine(GetProjectRoot(), OutputAssetDir));
                    }
                }
            }

            EditorGUILayout.EndScrollView();
        }

        void Bake()
        {
            string text = (labelText ?? "").Trim();
            if (string.IsNullOrEmpty(text))
            {
                SetStatus("请先输入要显示的文字。", MessageType.Warning);
                return;
            }

            string name = string.IsNullOrWhiteSpace(outputName) ? text : outputName.Trim();
            name = Regex.Replace(name, "[\\\\/:*?\"<>|]", "_");
            if (string.IsNullOrEmpty(name))
            {
                SetStatus("输出文件名无效。", MessageType.Warning);
                return;
            }

            string root = GetProjectRoot();
            string scriptPath = Path.Combine(root, PythonScriptRelative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(scriptPath))
            {
                SetStatus("找不到烘焙脚本：" + scriptPath, MessageType.Error);
                return;
            }

            string outDir = Path.Combine(root, OutputAssetDir.Replace('/', Path.DirectorySeparatorChar));
            string args =
                " " + Quote(scriptPath) +
                " " + Quote(text) +
                " --name " + Quote(name) +
                " --out-dir " + Quote(outDir) +
                " --display-width " + displayWidth +
                " --display-height " + displayHeight +
                " --font-size " + fontSize +
                " --stroke " + stroke +
                " --fill " + Quote("#" + ColorUtility.ToHtmlStringRGB(fillColor)) +
                " --stroke-color " + Quote("#" + ColorUtility.ToHtmlStringRGB(strokeColor));

            if (!RunPython(root, args, out string output))
            {
                SetStatus("烘焙失败：\n" + output, MessageType.Error);
                Debug.LogError("[WorldHoverSignBaker] " + output);
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            previewAssetPath = OutputAssetDir + "/" + name + ".png";
            preview = AssetDatabase.LoadAssetAtPath<Texture2D>(previewAssetPath);
            if (preview == null)
            {
                SetStatus("脚本执行成功，但未找到贴图：" + previewAssetPath + "\n" + output, MessageType.Warning);
                return;
            }

            SetStatus("已生成：" + previewAssetPath + "\n" + output.Trim(), MessageType.Info);
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(previewAssetPath);
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        void SetStatus(string message, MessageType type)
        {
            statusMessage = message;
            statusType = type;
            Repaint();
        }

        static string GetProjectRoot()
        {
            return Path.GetDirectoryName(Application.dataPath);
        }

        static string Quote(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";
        }

        static bool RunPython(string workingDirectory, string args, out string output)
        {
            string lastError = null;
            string[] candidates = { "python", "py" };
            foreach (string exe in candidates)
            {
                try
                {
                    var startInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = (exe == "py" ? "-3 " : "") + args,
                        WorkingDirectory = workingDirectory,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8,
                    };
                    startInfo.Environment["PYTHONIOENCODING"] = "utf-8";
                    using (var process = System.Diagnostics.Process.Start(startInfo))
                    {
                        if (process == null)
                        {
                            lastError = exe + " 启动失败";
                            continue;
                        }
                        string stdout = process.StandardOutput.ReadToEnd();
                        string stderr = process.StandardError.ReadToEnd();
                        process.WaitForExit();
                        if (process.ExitCode == 0)
                        {
                            output = (stdout + "\n" + stderr).Trim();
                            return true;
                        }
                        lastError = exe + " 退出码 " + process.ExitCode + "：\n" + stderr + "\n" + stdout;
                    }
                }
                catch (Exception ex)
                {
                    lastError = exe + " 不可用：" + ex.Message;
                }
            }
            output = lastError ?? "未找到可用的 Python。";
            return false;
        }
    }
}
