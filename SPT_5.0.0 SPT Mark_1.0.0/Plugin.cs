using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace SPTMark;

[BepInPlugin("com.zombieghost.sptmark", "SPTMark", "1.0.0")]
public sealed class Plugin : BasePlugin
{
    internal static ConfigEntry<bool> ShowEnemyMarkers;
    internal static ConfigEntry<bool> ShowTeammateMarkers;
    internal static ConfigEntry<bool> ShowDistance;
    internal static ConfigEntry<bool> RequireLineOfSight;
    internal static ConfigEntry<float> MarkerSize;
    internal static ConfigEntry<float> DistanceTextSize;
    internal static BepInEx.Logging.ManualLogSource PluginLog;

    private MarkerOverlay _overlay;

    public override void Load()
    {
        PluginLog = Log;
        const string section = "Visible Markers";
        ShowEnemyMarkers = Config.Bind(section, "Show enemy markers", true, "显示敌人头顶标记");
        ShowTeammateMarkers = Config.Bind(section, "Show teammate markers", true, "显示队友头顶标记");
        ShowDistance = Config.Bind(section, "Show distance", true, "显示目标距离");
        RequireLineOfSight = Config.Bind(section, "Only show visible targets", false,
            "开启后，仅在本地玩家能直接看到目标时显示标记和距离");
        MarkerSize = Config.Bind(section, "Marker size", 1f,
            new ConfigDescription("单独调整圆点大小", new AcceptableValueRange<float>(0.5f, 2f)));
        DistanceTextSize = Config.Bind(section, "Distance text size", 1f,
            new ConfigDescription("单独调整距离文字大小", new AcceptableValueRange<float>(0.5f, 2f)));

        _overlay = AddComponent<MarkerOverlay>();
        Log.LogInfo("Tarkov Visible Markers loaded.");
    }

    public override bool Unload()
    {
        if (_overlay != null)
        {
            UObject.Destroy(_overlay);
            _overlay = null;
        }

        return true;
    }
}

public sealed class MarkerOverlay : MonoBehaviour
{
    private static readonly BodyPartType[] BodyParts = (BodyPartType[])Enum.GetValues(typeof(BodyPartType));
    private const string FikaGroupId = "Fika";
    private const float RefreshInterval = 0.1f;
    private const float BaseDotPixelSize = 16f;
    private const float BaseDistanceFontSize = 16f;
    private static readonly Color EnemyMarkerColor = Color.red;
    private static readonly Color TeammateMarkerColor = new(0.15f, 0.85f, 0.2f, 1f);
    private static readonly Color EnemyDistanceColor = new(1f, 0.19f, 0.16f, 1f);
    private static readonly Color TeammateDistanceColor = new(0.16f, 0.72f, 1f, 1f);

    private readonly List<Marker> _markers = new();
    private float _nextRefresh;
    private Texture2D _markerTexture;
    private bool _markerTextureCreated;
    private Player _localPlayer;
    private Transform _localPlayerTransform;
    private GUIStyle _distanceStyle;

    public MarkerOverlay(IntPtr pointer) : base(pointer)
    {
    }

    public void Update()
    {
        if (Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + RefreshInterval;
            RefreshMarkers();
        }
    }

    public void LateUpdate()
    {
        UpdateMarkerPositions();
    }

    public void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || _markers.Count == 0)
        {
            return;
        }

        EnsureMarkerTexture();
        EnsureDistanceStyle();

        float dotSize = BaseDotPixelSize * Plugin.MarkerSize.Value;
        float distanceScale = Plugin.DistanceTextSize.Value;
        _distanceStyle.fontSize = Mathf.RoundToInt(BaseDistanceFontSize * distanceScale);

        foreach (Marker marker in _markers)
        {
            if (!marker.IsOnScreen || marker.ViewportPosition.z <= 0f)
            {
                continue;
            }

            Vector2 anchor = new(marker.ViewportPosition.x * Screen.width,
                (1f - marker.ViewportPosition.y) * Screen.height);
            if (anchor.x < 0f || anchor.x > Screen.width || anchor.y < 0f || anchor.y > Screen.height)
            {
                continue;
            }

            bool showMarker = marker.IsTeammate
                ? Plugin.ShowTeammateMarkers.Value
                : Plugin.ShowEnemyMarkers.Value;
            if (showMarker && _markerTexture != null)
            {
                GUI.color = marker.IsTeammate ? TeammateMarkerColor : EnemyMarkerColor;
                GUI.DrawTexture(new Rect(anchor.x - dotSize * 0.5f, anchor.y - dotSize,
                    dotSize, dotSize), _markerTexture, ScaleMode.ScaleToFit, true);
            }

            if (!Plugin.ShowDistance.Value)
            {
                continue;
            }

            Color color = marker.IsTeammate ? TeammateDistanceColor : EnemyDistanceColor;
            string distance = $"{marker.Distance:F1}m";
            float labelWidth = 120f * distanceScale;
            float labelHeight = BaseDistanceFontSize * distanceScale + 4f;
            Rect labelRect = new(anchor.x - labelWidth * 0.5f,
                anchor.y - dotSize - labelHeight - 2f, labelWidth, labelHeight);
            GUI.color = Color.black;
            GUI.Label(new Rect(labelRect.x + 1f, labelRect.y + 1f, labelRect.width, labelRect.height),
                distance, _distanceStyle);
            GUI.color = color;
            GUI.Label(labelRect, distance, _distanceStyle);
        }

        GUI.color = Color.white;
    }

    private void EnsureMarkerTexture()
    {
        if (_markerTextureCreated)
        {
            return;
        }

        const int textureSize = 32;
        const float radius = 14.5f;
        Color32[] pixels = new Color32[textureSize * textureSize];
        for (int y = 0; y < textureSize; y++)
        {
            for (int x = 0; x < textureSize; x++)
            {
                float dx = x + 0.5f - textureSize * 0.5f;
                float dy = y + 0.5f - textureSize * 0.5f;
                float coverage = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                byte alpha = (byte)Mathf.RoundToInt(coverage * 255f);
                pixels[y * textureSize + x] = new Color32(255, 255, 255, alpha);
            }
        }

        _markerTexture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);
        _markerTexture.SetPixels32(pixels);
        _markerTexture.Apply();
        _markerTexture.filterMode = FilterMode.Bilinear;
        _markerTexture.wrapMode = TextureWrapMode.Clamp;
        _markerTextureCreated = true;
    }

    private void EnsureDistanceStyle()
    {
        if (_distanceStyle != null)
        {
            return;
        }

        _distanceStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.UpperCenter,
            fontStyle = FontStyle.Bold,
            clipping = TextClipping.Clip
        };
        _distanceStyle.normal.textColor = Color.white;
    }

    private void OnDestroy()
    {
        if (_markerTexture != null)
        {
            UObject.Destroy(_markerTexture);
            _markerTexture = null;
        }

        _markers.Clear();
        _localPlayer = null;
        _localPlayerTransform = null;
    }

    private void RefreshMarkers()
    {
        _markers.Clear();
        _localPlayer = null;
        _localPlayerTransform = null;
        if (!Plugin.ShowEnemyMarkers.Value && !Plugin.ShowTeammateMarkers.Value && !Plugin.ShowDistance.Value)
        {
            return;
        }

        if (!Singleton<GameWorld>.Instantiated)
        {
            return;
        }

        GameWorld world = Singleton<GameWorld>.Instance;
        if (world == null)
        {
            return;
        }

        Player localPlayer = world.MainPlayer;
        var players = world.AllAlivePlayersList;
        if (localPlayer == null || localPlayer.Profile?.Info == null || players == null)
        {
            return;
        }

        Camera camera = Camera.main;
        if (camera == null || localPlayer.Transform == null)
        {
            return;
        }

        _localPlayer = localPlayer;
        _localPlayerTransform = localPlayer.transform;
        string localGroupId = localPlayer.Profile.Info.GroupId;
        int playerCount = players.Count;

        for (int i = 0; i < playerCount; i++)
        {
            Player player = players[i];
            if (player == null || player == localPlayer || player.Transform == null ||
                player.PlayerBones == null || player.Profile?.Info == null)
            {
                continue;
            }

            bool isTeammate = IsTeammate(localGroupId, player);
            bool showMarker = isTeammate
                ? Plugin.ShowTeammateMarkers.Value
                : Plugin.ShowEnemyMarkers.Value;
            if (!showMarker && !Plugin.ShowDistance.Value)
            {
                continue;
            }

            _markers.Add(new Marker(player, isTeammate));
        }
    }

    private void UpdateMarkerPositions()
    {
        if (_markers.Count == 0)
        {
            return;
        }

        Camera camera = Camera.main;
        if (camera == null || _localPlayer == null || _localPlayerTransform == null)
        {
            _markers.Clear();
            _localPlayer = null;
            return;
        }

        Vector3 localPosition = _localPlayerTransform.position;
        bool requireLineOfSight = Plugin.RequireLineOfSight.Value;
        Vector3 localHeadPosition = Vector3.zero;
        int visibilityMask = 0;
        if (requireLineOfSight)
        {
            localHeadPosition = _localPlayer.MainParts[BodyPartType.head].Position;
            visibilityMask = LayersMaskController.HighPolyWithTerrainMask | LayersMaskController.Foliage;
        }

        for (int i = _markers.Count - 1; i >= 0; i--)
        {
            Marker marker = _markers[i];
            if (marker.Player == null || marker.Player.Transform == null || marker.Player.PlayerBones == null)
            {
                _markers.RemoveAt(i);
                continue;
            }

            Vector3 headPosition = marker.Player.MainParts[BodyPartType.head].Position + Vector3.up * 0.3f;
            Vector3 viewportPosition = camera.WorldToViewportPoint(headPosition);
            marker.IsOnScreen = IsInViewport(viewportPosition);
            if (marker.IsOnScreen && requireLineOfSight)
            {
                marker.IsOnScreen = HasLineOfSight(localHeadPosition, marker.Player, visibilityMask);
            }

            if (!marker.IsOnScreen)
            {
                continue;
            }

            float playerDistance = Vector3.Distance(localPosition, marker.Player.Transform.position);
            marker.Update(viewportPosition, playerDistance);
        }
    }

    private static bool HasLineOfSight(Vector3 startPosition, Player target, int layerMask)
    {
        foreach (BodyPartType bodyPart in BodyParts)
        {
            if (!Physics.Linecast(startPosition, target.MainParts[bodyPart].Position, layerMask))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInViewport(Vector3 viewportPosition)
    {
        return viewportPosition.z > 0f &&
               viewportPosition.x >= 0f && viewportPosition.x <= 1f &&
               viewportPosition.y >= 0f && viewportPosition.y <= 1f;
    }

    private static bool IsTeammate(string localGroupId, Player player)
    {
        string groupId = player.Profile.Info.GroupId;
        bool isFikaGroup = string.Equals(groupId, FikaGroupId, StringComparison.Ordinal);
        bool sharesLocalGroup = !string.IsNullOrEmpty(localGroupId) &&
                                string.Equals(groupId, localGroupId, StringComparison.Ordinal) &&
                                (!isFikaGroup || !player.IsAI);

        return sharesLocalGroup || (isFikaGroup && !player.IsAI);
    }

    private sealed class Marker
    {
        public Marker(Player player, bool isTeammate)
        {
            Player = player;
            IsTeammate = isTeammate;
        }

        public Player Player { get; }
        public bool IsTeammate { get; }
        public bool IsOnScreen { get; set; }
        public Vector3 ViewportPosition { get; private set; }
        public float Distance { get; private set; }

        public void Update(Vector3 viewportPosition, float distance)
        {
            ViewportPosition = viewportPosition;
            Distance = distance;
        }
    }
}
