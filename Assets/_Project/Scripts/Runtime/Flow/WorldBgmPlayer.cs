using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace Aoqi.Runtime.Flow
{
    public sealed class WorldBgmPlayer : MonoBehaviour
    {
        public static WorldBgmPlayer Instance { get; private set; }

        AudioSource source;
        readonly Dictionary<string, AudioClip> clipCache = new();
        string currentRelPath;
        Coroutine loadRoutine;

        public bool IsMuted { get; private set; }
        public event Action<bool> OnMuteChanged;

        public static WorldBgmPlayer EnsureInstance()
        {
            if (Instance != null) return Instance;
            var flow = GameFlowManager.EnsureInstance();
            var existing = flow.GetComponent<WorldBgmPlayer>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            return flow.gameObject.AddComponent<WorldBgmPlayer>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            source = gameObject.GetComponent<AudioSource>();
            if (source == null) source = gameObject.AddComponent<AudioSource>();
            source.loop = true;
            source.playOnAwake = false;
            source.volume = 0.55f;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.IsValid() && string.Equals(scene.name, GameFlowManager.BattleSceneName, StringComparison.Ordinal))
                StopBgm();
        }

        public void StopBgm()
        {
            if (loadRoutine != null)
            {
                StopCoroutine(loadRoutine);
                loadRoutine = null;
            }
            currentRelPath = null;
            if (source != null)
                source.Stop();
        }

        public void ToggleMute()
        {
            SetMuted(!IsMuted);
        }

        public void SetMuted(bool muted)
        {
            IsMuted = muted;
            if (source != null) source.mute = muted;
            OnMuteChanged?.Invoke(IsMuted);
        }

        public void PlayBgm(string primaryRelPath, string fallbackRelPath = "audio/bgm/bgm_default.mp3")
        {
            string resolvedRel = ResolveExistingRelativePath(primaryRelPath)
                              ?? ResolveExistingRelativePath(fallbackRelPath);
            if (string.IsNullOrEmpty(resolvedRel))
            {
                Debug.LogWarning($"[WorldBgmPlayer] No BGM file found for '{primaryRelPath}' or '{fallbackRelPath}'.");
                return;
            }

            if (string.Equals(currentRelPath, resolvedRel, StringComparison.OrdinalIgnoreCase) && source.isPlaying)
                return;

            currentRelPath = resolvedRel;
            if (clipCache.TryGetValue(resolvedRel, out var cached) && cached != null)
            {
                StartClip(cached);
                return;
            }

            if (loadRoutine != null) StopCoroutine(loadRoutine);
            loadRoutine = StartCoroutine(LoadAndPlayRoutine(resolvedRel));
        }

        string ResolveExistingRelativePath(string relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath)) return null;
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string full = Path.Combine(baseDir, relPath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full)) return relPath;

            // Also try .wav if .mp3 requested (or vice versa)
            string alt = Path.ChangeExtension(relPath, relPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ? ".wav" : ".mp3");
            string altFull = Path.Combine(baseDir, alt.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(altFull) ? alt : null;
        }

        IEnumerator LoadAndPlayRoutine(string relPath)
        {
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), relPath.Replace('/', Path.DirectorySeparatorChar));
            string uri = new Uri(full).AbsoluteUri;
            AudioType type = relPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? AudioType.WAV : AudioType.MPEG;

            using var req = UnityWebRequestMultimedia.GetAudioClip(uri, type);
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[WorldBgmPlayer] Failed to load BGM '{full}': {req.error}");
                yield break;
            }

            var clip = DownloadHandlerAudioClip.GetContent(req);
            if (clip == null) yield break;
            clip.name = Path.GetFileNameWithoutExtension(relPath);
            clipCache[relPath] = clip;

            if (string.Equals(currentRelPath, relPath, StringComparison.OrdinalIgnoreCase))
                StartClip(clip);
        }

        void StartClip(AudioClip clip)
        {
            if (source == null || clip == null) return;
            source.clip = clip;
            source.mute = IsMuted;
            source.Play();
        }
    }
}
