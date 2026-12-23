using System;
using Aoqi.Data;
using Aoqi.Runtime.World;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime.Quest
{
    public interface IWorldQuestHost
    {
        string CurrentMapId { get; }
        bool TryNavigateToMap(string mapId);
        void SetMovementLocked(bool locked);
        event Action<string> OnMapEntered;
    }

    /// <summary>
    /// Optional extension implemented by hosts that support official scene-based quest navigation,
    /// in-scene NPC head markers (! / ?), and automatic scene transitions during quest playback.
    /// </summary>
    public interface IQuestSceneStageHost : IWorldQuestHost
    {
        bool SupportsQuestWorldLoop(int questId);
        void FocusQuestInWorld(int questId, string targetScene, int targetNpcId, bool isAccepted, bool autoStartDialogue);
        void TransitionQuestScene(int questId, string targetScene, Action onSceneReady);
        void RefreshWorldNpcs();
    }

    internal sealed class WorldSceneQuestAutoAdapter : IWorldQuestHost, IDisposable
    {
        WorldMapController maps;
        WorldPlayerController player;

        public event Action<string> OnMapEntered;
        public string CurrentMapId => Maps?.CurrentMap?.Id;

        WorldMapController Maps
        {
            get
            {
                if (maps == null)
                {
                    maps = Object.FindObjectOfType<WorldMapController>();
                    if (maps != null) maps.OnMapChanged += OnChanged;
                }
                return maps;
            }
        }

        void OnChanged(WorldMapDef def) => OnMapEntered?.Invoke(def.Id);
        public bool TryNavigateToMap(string mapId) => Maps != null && maps.LoadMap(mapId);

        public void SetMovementLocked(bool locked)
        {
            if (player == null) player = Object.FindObjectOfType<WorldPlayerController>();
            if (player != null) player.SetMovementLocked(locked);
        }

        public void Dispose()
        {
            if (maps != null) maps.OnMapChanged -= OnChanged;
        }
    }
}
