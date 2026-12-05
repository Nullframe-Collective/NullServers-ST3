using Il2Cpp;
using Il2CppInterop.Runtime;
using NullServers.Players;
using UnityEngine;

namespace NullServers.UI;

internal sealed class PlayerNameplates(PlayerProfiles profiles)
{
    private sealed record Entry(PlayerNetworkController Player, Renderer Head);

    private Entry[] _players = Array.Empty<Entry>();
    private float _scanAt;
    private GUIStyle _style;

    internal void Update(bool enabled)
    {
        if (!enabled)
        {
            _players = Array.Empty<Entry>();
            _scanAt = 0f;
            return;
        }

        if (Time.unscaledTime < _scanAt)
        {
            return;
        }

        _scanAt = Time.unscaledTime + 0.25f;
        _players = UnityEngine.Object.FindObjectsOfType<PlayerNetworkController>()
            .Where(player => player.IsClientInitialized && (!player.IsOwner || PhotoMode.OwnName))
            .Select(player => new Entry(
                player,
                player.GetComponentInChildren(
                    Il2CppType.Of<SyncCustomization>(),
                    true)?.Cast<SyncCustomization>()?.Head)).ToArray();
    }

    internal void Draw(GUIStyle source, bool others)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        Camera camera = Camera.main;
        if (!camera)
        {
            return;
        }

        _style ??= new GUIStyle(source ?? GUI.skin.label)
        {
            richText = true,
            alignment = TextAnchor.LowerCenter,
            wordWrap = false,
            clipping = TextClipping.Overflow
        };
        if (source != null)
        {
            _style.font = source.font;
        }

        float scale = OFCAPKHLKGB.POGNJBAHFPL(1f);
        _style.fontSize = Mathf.Max(12, Mathf.RoundToInt(22f * scale));
        _style.normal.textColor = Color.white;
        Color previous = GUI.color;

        try
        {
            foreach (Entry entry in _players)
            {
                PlayerNetworkController player = entry.Player;
                if (!player
                    || !others && !player.IsOwner
                    || !player.gameObject.activeInHierarchy
                    || !player.Damage
                    || player.Damage.Health <= 0f)
                {
                    continue;
                }

                float size = Mathf.Max(0.1f, Mathf.Abs(player.transform.lossyScale.y));
                Vector3 anchor = entry.Head
                    ? entry.Head.bounds.center + Vector3.up * entry.Head.bounds.extents.y
                    : player.transform.position + Vector3.up * (2f * size);
                Vector3 screen = camera.WorldToScreenPoint(anchor + Vector3.up * (0.35f * size));
                if (screen.z <= 0f
                    || screen.x < 0f
                    || screen.x > Screen.width
                    || screen.y < 0f
                    || screen.y > Screen.height)
                {
                    continue;
                }

                if (!player.IsOwner
                    && ChatPanel.Visibility(player) is PlayerNameVisibility.Hidden or PlayerNameVisibility.Marker)
                {
                    continue;
                }

                bool styled = profiles.TryGetNameStyle(player.OwnerId, out var profile);
                string name = styled ? RoleTags.Prefix(player.OwnerId) + profile.RichName : player.DisplayName;
                string shadow = styled ? RoleTags.OutlinePrefix(player.OwnerId) + profile.Nickname : name;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                float width = Mathf.Min(Screen.width, 600f * scale);
                Rect area = new(
                    Mathf.Round(screen.x - width * 0.5f),
                    Mathf.Round(Screen.height - screen.y - 32f * scale),
                    Mathf.Round(width),
                    Mathf.Round(32f * scale));
                float step = Mathf.Max(1f, Mathf.Round(scale));
                GUI.color = new Color(0f, 0f, 0f, 0.85f);
                GUI.Label(new Rect(area.x + step, area.y + step, area.width, area.height), shadow, _style);
                GUI.color = Color.white;
                GUI.Label(area, name, _style);
            }
        }
        finally
        {
            GUI.color = previous;
        }
    }
}
