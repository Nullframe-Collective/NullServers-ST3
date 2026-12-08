using System.Text.Json;
using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppInterop.Runtime;
using NullServers.Additional;
using NullServers.Customization;
using NullServers.Network;
using NullServers.Game;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed class RoomAmbience
{
    private sealed record Tool(WeaponScript Weapon, int Kind, Flashlight[] Switches, Light[] Lights);

    private sealed record BeamDefaults(Light Source, Color Color, float Intensity, float Range)
    {
        internal BeamDefaults(Light light) : this(light, light.color, light.intensity, light.range) { }

        internal void Restore()
        {
            if (!Source)
            {
                return;
            }

            Source.color = Color;
            Source.intensity = Intensity;
            Source.range = Range;
        }
    }

    private sealed class Remote : IDisposable
    {
        internal GameObject Root;
        internal AudioSource Steps;
        internal Light Light;
        internal Light FillLight;
        internal PlayerLightState Applied;
        internal PlayerNetworkController Player;
        internal readonly FootstepMotion Motion = new();
        internal Vector3 Previous;
        internal bool Seeded;

        public void Dispose()
        {
            if (Root)
            {
                Object.Destroy(Root);
            }
        }
    }

    private sealed class ModelTint
    {
        internal Light[] Spotlights = Array.Empty<Light>();
        internal float ScanAt;
        internal string Tint = "";
        internal Color Color = Color.white;
        internal readonly Dictionary<IntPtr, (Light Light, Color Color)> Defaults = new();
        internal readonly HashSet<IntPtr> Lit = new();
        internal readonly List<IntPtr> Stale = new();

        internal void RestoreUnlit()
        {
            Stale.Clear();
            foreach (var (pointer, original) in Defaults)
            {
                if (!Lit.Contains(pointer))
                {
                    if (original.Light)
                    {
                        original.Light.color = original.Color;
                    }

                    Stale.Add(pointer);
                }
            }

            foreach (IntPtr pointer in Stale)
            {
                Defaults.Remove(pointer);
            }
        }
    }

    private readonly SandboxWorld _world;
    private readonly Dictionary<int, ModelTint> _tints = new();

    private readonly Dictionary<int, string> _colors = new();
    private readonly List<int> _tintStale = new();
    private readonly Dictionary<int, PlayerLightState> _states = new();
    private readonly Dictionary<int, Remote> _remote = new();
    private readonly Dictionary<int, float> _requests = new();
    private readonly Dictionary<int, Texture> _cookies = new();
    private bool _loadedCookies;
    private readonly Dictionary<string, AudioClip[]> _steps = new(StringComparer.Ordinal);
    private AudioClip[] _defaultSteps = Array.Empty<AudioClip>();
    private WeaponManager _manager;
    private Tool[] _tools = Array.Empty<Tool>();
    private PlayerLightState _sent;
    private Flashlight _mounted;
    private BeamDefaults _primaryDefaults;
    private BeamDefaults _fillDefaults;
    private readonly Dictionary<IntPtr, BeamDefaults> _viewDefaults = new();
    private readonly List<Light> _viewSpotlights = new();
    private readonly HashSet<IntPtr> _viewLit = new();
    private readonly List<IntPtr> _viewStale = new();
    private float _viewScanAt;
    private float _scanAt;
    private float _sendAt;
    private float _repeatAt;
    private float _stepAt;
    private bool _loadedSteps;

    internal RoomAmbience(SandboxWorld world) => _world = world;

    internal string Request(int sender, string data)
    {
        if (_requests.TryGetValue(sender, out float at) && Time.unscaledTime - at < 0.1f)
        {
            return null;
        }

        _requests[sender] = Time.unscaledTime;
        PlayerLightState state = JsonPacket.Read<PlayerLightState>(data, 1024);
        if (state?.Valid != true)
        {
            return "Invalid player light state.";
        }

        PlayerNetworkController player = SandboxWorld.Avatar(sender);
        if (state.Enabled && (!player || !player.Damage || player.Damage.Health <= 0f || _world.Living.IsDown(sender)))
        {
            state = new();
        }

        Apply(sender, state);
        _world.Send(_world.Message(SandboxKind.PlayerLight) with
        {
            Id = sender,
            Data = JsonSerializer.Serialize(state)
        });
        return null;
    }

    internal void Receive(int sender, string data)
    {
        if (sender is < 0 or > 4095)
        {
            return;
        }

        PlayerLightState state = JsonPacket.Read<PlayerLightState>(data, 1024);
        if (state?.Valid == true)
        {
            Apply(sender, state);
        }
    }

    private void Apply(int id, PlayerLightState state)
    {
        if (state.Enabled)
        {
            _states[id] = state;
            _colors[id] = state.Color;
        }
        else
        {
            _states.Remove(id);
        }
    }

    internal void Snapshot(NetworkConnection connection)
    {
        foreach (var pair in _states)
        {
            _world.Queue(_world.Message(SandboxKind.PlayerLight) with
            {
                Id = pair.Key,
                Data = JsonSerializer.Serialize(pair.Value)
            }, connection);
        }
    }

    internal void Disconnect(int id)
    {
        if (_tints.Remove(id, out ModelTint tint))
        {
            tint.Lit.Clear();
            tint.RestoreUnlit();
        }

        _states.Remove(id);
        _colors.Remove(id);
        _requests.Remove(id);
        if (_remote.Remove(id, out var remote))
        {
            remote.Dispose();
        }
    }

    private (int Kind, Light Main, Light Fill) LocalBeam(bool configure)
    {
        if (Time.unscaledTime >= _scanAt)
        {
            _scanAt = Time.unscaledTime + 1f;
            GameObject root = GameObject.FindWithTag("WeaponManager");
            _manager = root ? root.GetComponent(Il2CppType.Of<WeaponManager>())?.Cast<WeaponManager>() : null;
            _tools = _manager ? Tools(_manager.gameObject).ToArray() : Array.Empty<Tool>();
            _mounted = MountedFlashlight(_manager);
        }

        if (!_manager || !_manager.gameObject.activeInHierarchy)
        {
            return default;
        }

        WeaponScript current = _manager.CurrentWeapon;
        Tool tool = _tools.FirstOrDefault(value => value.Weapon && value.Weapon.gameObject.activeInHierarchy &&
            (!current || current == value.Weapon));
        Flashlight control = tool?.Switches.FirstOrDefault(value => SwitchedBeam(value));
        Light light = control ? control.Beam : tool?.Switches.Length == 0 ? tool.Lights.FirstOrDefault(IsLit) : null;
        if (configure && !light && tool != null)
        {
            light = tool.Lights.FirstOrDefault(IsLit);
            if (!light)
            {
                Flashlight source = tool.Switches.FirstOrDefault(value => value && value.Beam);
                light = source ? source.Beam : null;
            }
        }

        int kind = tool?.Kind ?? 0;
        Light fill = null;
        if (light)
        {
            fill = tool.Lights.FirstOrDefault(value => value != light
                && value
                && value.type == LightType.Spot
                && IsLit(value));
        }
        else if ((configure || current && current.gameObject.activeInHierarchy)
            && (!current || Kind(current.name) == 0))
        {
            light = configure && _mounted ? _mounted.Beam : SwitchedBeam(_mounted);
            kind = PlayerLightState.WeaponAttachment;
        }

        return (kind, light, fill);
    }

    internal void TintRemoteModels()
    {
        foreach (var (id, colorText) in _colors)
        {
            PlayerNetworkController player = id == _world.LocalId ? null : SandboxWorld.Avatar(id);
            if (!player)
            {
                continue;
            }

            if (!_tints.TryGetValue(id, out ModelTint tint))
            {
                tint = new ModelTint();
                _tints[id] = tint;
            }

            if (Time.unscaledTime >= tint.ScanAt)
            {
                tint.ScanAt = Time.unscaledTime + 1f;
                tint.Spotlights = player.GetComponentsInChildren<Light>(true)
                    .Where(light => light && light.type == LightType.Spot)
                    .ToArray();
            }

            if (tint.Tint != colorText)
            {
                tint.Tint = colorText;
                tint.Color = ColorUtility.TryParseHtmlString(colorText, out Color parsed) ? parsed : Color.white;
            }

            tint.Lit.Clear();
            foreach (Light light in tint.Spotlights)
            {
                if (!light || !light.isActiveAndEnabled)
                {
                    continue;
                }

                tint.Defaults.TryAdd(light.Pointer, (light, light.color));
                tint.Lit.Add(light.Pointer);
                light.color = tint.Color;
            }

            if (tint.Defaults.Count != tint.Lit.Count)
            {
                tint.RestoreUnlit();
            }
        }

        _tintStale.Clear();
        foreach (var (id, tint) in _tints)
        {
            if (!_colors.ContainsKey(id) || id == _world.LocalId)
            {
                tint.Lit.Clear();
                tint.RestoreUnlit();
                _tintStale.Add(id);
            }
        }

        foreach (int id in _tintStale)
        {
            _tints.Remove(id);
        }
    }

    internal void UpdateLocalLights(bool inRoom)
    {
        FlashlightSettings settings = ClientPreferences.Flashlight;
        if (!inRoom || !settings.Enabled || _world.Effects(_world.LocalId).Ghost)
        {
            RestoreLocalLights();
            return;
        }

        var (kind, light, fill) = LocalBeam(configure: true);
        if (!light)
        {
            RestoreLocalLights();
            return;
        }

        Customize(settings, kind, light, fill);
        CustomizeView(settings, kind, light, fill);
    }

    private void CustomizeView(FlashlightSettings settings, int kind, Light light, Light fill)
    {
        if (kind is not (PlayerLightState.Flashlight or PlayerLightState.ClassicFlashlight or PlayerLightState.Torch)
            || _primaryDefaults == null)
        {
            RestoreViewLights();
            return;
        }

        if (Time.unscaledTime >= _viewScanAt)
        {
            _viewScanAt = Time.unscaledTime + 1f;
            FindViewSpotlights();
        }

        ColorUtility.TryParseHtmlString(settings.Color, out var color);
        bool changed = false;
        _viewLit.Clear();
        foreach (Light view in _viewSpotlights)
        {
            if (!view || view == light || view == fill || !view.isActiveAndEnabled)
            {
                continue;
            }

            if (!_viewDefaults.TryGetValue(view.Pointer, out BeamDefaults defaults))
            {
                if (view.intensity <= 0f || view.range <= 1f)
                {
                    continue;
                }

                defaults = new BeamDefaults(view);
                _viewDefaults[view.Pointer] = defaults;
                changed = true;
            }

            _viewLit.Add(view.Pointer);
            view.color = color;
            view.intensity = settings.Intensity * Mathf.Clamp01(defaults.Intensity / _primaryDefaults.Intensity);
            view.range = Mathf.Clamp(settings.Range * (defaults.Range / _primaryDefaults.Range), 1.01f, settings.Range);
        }

        if (_viewDefaults.Count != _viewLit.Count)
        {
            _viewStale.Clear();
            foreach (var (pointer, defaults) in _viewDefaults)
            {
                if (!_viewLit.Contains(pointer))
                {
                    defaults.Restore();
                    _viewStale.Add(pointer);
                }
            }

            foreach (IntPtr pointer in _viewStale)
            {
                _viewDefaults.Remove(pointer);
            }

            changed = true;
        }

        if (changed && _viewDefaults.Count > 0)
        {
            MelonLoader.MelonLogger.Msg("Flashlight colour also applied to " + _viewDefaults.Count + " view light(s).");
        }
    }

    private void FindViewSpotlights()
    {
        _viewSpotlights.Clear();
        Transform rig = _manager ? _manager.transform.parent : null;
        Transform root = rig && rig.parent ? rig.parent : rig;
        if (!root)
        {
            return;
        }

        foreach (Light candidate in root.GetComponentsInChildren<Light>(true))
        {
            if (candidate && candidate.type == LightType.Spot)
            {
                _viewSpotlights.Add(candidate);
            }
        }
    }

    private void RestoreViewLights()
    {
        if (_viewDefaults.Count == 0)
        {
            return;
        }

        foreach (BeamDefaults defaults in _viewDefaults.Values)
        {
            defaults.Restore();
        }

        _viewDefaults.Clear();
        _viewLit.Clear();
    }

    private PlayerLightState Local()
    {
        PlayerNetworkController player = SandboxWorld.Avatar(_world.LocalId);
        if (!player || !player.Damage || player.Damage.Health <= 0f || _world.Effects(_world.LocalId).Ghost)
        {
            return new();
        }

        var (kind, light, fill) = LocalBeam(configure: false);
        if (!light)
        {
            return new();
        }

        PlayerLightBeam beam = Beam(player, light);
        return new PlayerLightState(kind, true, beam.Rotation, beam.Offset, beam.Shape, beam.Color, beam.Intensity, beam.Range,
            beam.Angle, fill ? Beam(player, fill) : null, beam.InnerAngle);
    }

    private void Customize(FlashlightSettings settings, int kind, Light light, Light fill)
    {
        if (kind is not (PlayerLightState.Flashlight or PlayerLightState.ClassicFlashlight or
            PlayerLightState.Torch or PlayerLightState.WeaponAttachment))
        {
            RestoreLocalLights();
            return;
        }

        if (_primaryDefaults?.Source != light || _fillDefaults?.Source != fill)
        {
            RestoreLocalLights();
            _primaryDefaults = new(light);
            _fillDefaults = fill ? new(fill) : null;
        }

        ColorUtility.TryParseHtmlString(settings.Color, out var color);
        light.color = color;
        light.intensity = settings.Intensity;
        light.range = settings.Range;

        if (fill)
        {
            fill.color = color;
            fill.intensity = settings.Intensity * Mathf.Clamp01(_fillDefaults.Intensity / _primaryDefaults.Intensity);
            fill.range = Mathf.Clamp(
                settings.Range * (_fillDefaults.Range / _primaryDefaults.Range),
                1.01f,
                settings.Range);
        }
    }

    private void RestoreLocalLights()
    {
        RestoreViewLights();
        _primaryDefaults?.Restore();
        _fillDefaults?.Restore();
        _primaryDefaults = _fillDefaults = null;
    }

    private static Flashlight MountedFlashlight(WeaponManager manager) => manager
        ? manager.GetComponentInParent(Il2CppType.Of<Flashlight>(), true)?.TryCast<Flashlight>() : null;

    private static Light SwitchedBeam(Flashlight control) => control && control.IsOn && control.Beam &&
        control.Beam.intensity > 0f && control.Beam.range > 1f ? control.Beam : null;

    private static IEnumerable<Tool> Tools(GameObject root)
    {
        foreach (WeaponScript weapon in root.GetComponentsInChildren<WeaponScript>(true))
        {
            int kind = Kind(weapon.name);
            Flashlight[] switches = weapon.GetComponentsInChildren<Flashlight>(true).Where(value => value
                && value.Beam).ToArray();
            Light[] lights = weapon.GetComponentsInChildren<Light>(true)
                .Where(value => value && (kind != 0 || switches.Any(control => control.Beam == value) ||
                    value.type == LightType.Spot && (value.name.Contains(
                        "Flashlight",
                        StringComparison.OrdinalIgnoreCase) ||
                        value.transform.parent.name.Contains(
                            "Flashlight",
                            StringComparison.OrdinalIgnoreCase)))).ToArray();
            if (kind != 0 || switches.Length > 0 || lights.Length > 0)
            {
                yield return new Tool(weapon, kind == 0 ? PlayerLightState.WeaponAttachment : kind, switches, lights);
            }
        }
    }

    private static bool IsLit(Light light) => light && light.enabled && light.gameObject.activeInHierarchy &&
        light.intensity > 0f && light.range > 1f;

    private static PlayerLightBeam Beam(PlayerNetworkController player, Light light)
    {
        Vector3 offset = Vector3.ClampMagnitude(player.transform.InverseTransformPoint(light.transform.position), 12f);
        return new PlayerLightBeam(SandboxWorld.Rotation(light.transform.rotation), SandboxWorld.Point(offset),
            light.type == LightType.Point
                ? 0
                : 1, "#" + ColorUtility.ToHtmlStringRGB(light.color), Mathf.Clamp(
                    light.intensity,
                    0f,
                    PlayerLightState.MaxIntensity),
            Mathf.Clamp(
                light.range,
                0.1f,
                PlayerLightState.MaxRange), Mathf.Clamp(light.spotAngle, 10f, 100f), Mathf.Clamp(
                light.innerSpotAngle,
                0f,
                Mathf.Clamp(light.spotAngle, 10f, 100f)));
    }

    private void LoadCookies()
    {
        if (_loadedCookies)
        {
            return;
        }

        GameObject prefab = Resources.Load<GameObject>("NetworkPlayer2");
        if (!prefab)
        {
            return;
        }

        foreach (Tool tool in Tools(prefab))
        {
            Flashlight control = tool.Switches.FirstOrDefault(value => value.Beam.cookie);
            if (control)
            {
                _cookies.TryAdd(tool.Kind, control.Beam.cookie);
            }
        }

        WeaponManager manager = prefab.GetComponentInChildren(
            Il2CppType.Of<WeaponManager>(),
            true)?.TryCast<WeaponManager>();
        Flashlight mounted = MountedFlashlight(manager);
        if (mounted && mounted.Beam && mounted.Beam.cookie)
        {
            _cookies[PlayerLightState.WeaponAttachment] = mounted.Beam.cookie;
        }

        _loadedCookies = true;
    }

    private static bool SameFill(
        PlayerLightBeam first,
        PlayerLightBeam second) => first == null || second == null ? first == second :
        first.Shape == second.Shape && first.Color == second.Color && first.Intensity == second.Intensity && first.Range == second.Range &&
        first.Angle == second.Angle && first.InnerAngle == second.InnerAngle && Quaternion.Angle(
            SandboxWorld.Quaternion(first.Rotation),
            SandboxWorld.Quaternion(second.Rotation)) < 3f &&
        Vector3.Distance(SandboxWorld.Vector(first.Offset), SandboxWorld.Vector(second.Offset)) < 0.05f;

    private static int Kind(string name) => name switch
    {
        "Flashlight" => PlayerLightState.Flashlight,
        "FlashlightClassic" => PlayerLightState.ClassicFlashlight,
        "Torch" => PlayerLightState.Torch,
        "Camera" => 4,
        _ => 0
    };

    private void SendLocal()
    {
        if (Time.unscaledTime < _sendAt)
        {
            return;
        }

        _sendAt = Time.unscaledTime + 0.25f;
        PlayerLightState state = Local();
        bool same = _sent != null && _sent.Tool == state.Tool && _sent.Enabled == state.Enabled && (!state.Enabled ||
            Quaternion.Angle(SandboxWorld.Quaternion(_sent.Rotation), SandboxWorld.Quaternion(state.Rotation)) < 3f &&
            Vector3.Distance(SandboxWorld.Vector(_sent.Offset), SandboxWorld.Vector(state.Offset)) < 0.05f &&
            _sent.Shape == state.Shape && _sent.Color == state.Color && _sent.Intensity == state.Intensity && _sent.Range == state.Range &&
            _sent.Angle == state.Angle && _sent.InnerAngle == state.InnerAngle && SameFill(_sent.Fill, state.Fill));
        if (same && Time.unscaledTime < _repeatAt)
        {
            return;
        }

        if (!state.Enabled && _sent?.Enabled != true && same)
        {
            return;
        }

        _sent = state;
        _repeatAt = Time.unscaledTime + 3f;
        _world.Submit(_world.Message(SandboxKind.PlayerLight) with
        {
            Data = JsonSerializer.Serialize(state)
        });
    }

    private void LoadSteps()
    {
        if (_loadedSteps)
        {
            return;
        }

        _loadedSteps = true;
        GameObject prefab = Resources.Load<GameObject>("NetworkPlayer2");
        FPSSoundController controller = prefab
            ? prefab.GetComponentInChildren(Il2CppType.Of<FPSSoundController>(), true)?.Cast<FPSSoundController>()
            : null;
        if (!controller)
        {
            return;
        }

        _defaultSteps = controller.FootstepClips?.Where(clip => clip).ToArray() ?? Array.Empty<AudioClip>();
        if (controller.SurfaceFootsteps != null)
        {
            foreach (var entry in controller.SurfaceFootsteps.ToArray())
            {
                if (entry == null || entry.sounds == null)
                {
                    continue;
                }

                _steps[entry.theTag ?? ""] = entry.sounds.Where(clip => clip).ToArray();
            }
        }
    }

    private Remote Actor(int id, PlayerNetworkController player)
    {
        if (_remote.TryGetValue(id, out var value) && value.Player == player && value.Root)
        {
            return value;
        }

        value?.Dispose();
        GameObject root = new("NullFramePlayerAmbience-" + id);
        root.transform.SetParent(player.transform, false);
        AudioSource source = root.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.volume = 0.65f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1.5f;
        source.priority = 96;
        AudioRouting.Effects(source);
        value = new Remote { Root = root, Player = player, Steps = source };
        _remote[id] = value;
        return value;
    }

    private static bool Ground(PlayerNetworkController player, out RaycastHit ground, out float stride)
    {
        Bounds bounds = player.Model
            ? SandboxAssets.BoundsOf(player.Model.gameObject)
            : new Bounds(player.transform.position + Vector3.up, new Vector3(1f, 2f, 1f));
        stride = Mathf.Clamp(bounds.size.y * 0.4f, 0.4f, 4f);
        Ray ray = new(bounds.center + Vector3.up * 0.1f, Vector3.down);

        foreach (RaycastHit hit in Physics.RaycastAll(
            ray,
            Mathf.Min(12f, bounds.extents.y + 0.45f),
            ~((1 << 2) | (1 << 9)),
            QueryTriggerInteraction.Ignore).OrderBy(hit => hit.distance))
        {
            if (hit.transform.GetComponentInParent(Il2CppType.Of<PlayerNetworkController>())
                || hit.transform.GetComponentInParent(Il2CppType.Of<PlayerMonster>()))
            {
                continue;
            }

            ground = hit;
            return true;
        }

        ground = default;
        return false;
    }

    private void Step(Remote remote, bool tick, float distance)
    {
        if (!tick)
        {
            return;
        }

        Vector3 position = remote.Player.transform.position;
        bool moved = remote.Seeded && (position - remote.Previous).sqrMagnitude > 0.0006f;
        remote.Previous = position;
        remote.Seeded = true;
        remote.Steps.maxDistance = Mathf.Max(1.5f, distance);

        if (distance <= 0f)
        {
            remote.Steps.Stop();
        }

        bool grounded = false;
        RaycastHit ground = default;
        float stride = 0.85f;
        if (moved && distance > 0f)
        {
            grounded = Ground(remote.Player, out ground, out stride);
        }

        string movement = remote.Player.MovementAnimation;
        bool low = movement?.Contains("Crouch", StringComparison.OrdinalIgnoreCase) == true ||
            movement?.Contains("Prone", StringComparison.OrdinalIgnoreCase) == true;
        bool running = !low && movement?.Contains("Run", StringComparison.OrdinalIgnoreCase) == true;
        double interval = running ? 0.38d : low ? 0.65d : 0.48d;
        bool play = remote.Motion.Sample(
            SandboxWorld.Point(position),
            Time.unscaledTimeAsDouble,
            grounded,
            stride,
            interval);
        if (!play || distance <= 0f)
        {
            return;
        }

        LoadSteps();
        string surface = ground.collider ? ground.collider.tag : "";
        AudioClip[] sounds = _steps.GetValueOrDefault(surface) ?? _defaultSteps;
        if (sounds.Length == 0)
        {
            return;
        }

        remote.Root.transform.localPosition = Vector3.zero;
        remote.Steps.PlayOneShot(sounds[UnityEngine.Random.Range(0, sounds.Length)], running ? 1f : low ? 0.5f : 0.75f);
    }

    private static Light CreateLight(Transform parent, string name)
    {
        GameObject source = new(name);
        source.transform.SetParent(parent, false);
        Light light = source.AddComponent(Il2CppType.Of<Light>()).Cast<Light>();
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.ForcePixel;
        light.enabled = false;
        return light;
    }

    private static void DrawLight(Light light, Rotation4 rotation, Point3 offset, int shape, string tint, float intensity,
        float range, float angle, float innerAngle, Texture cookie, bool changed)
    {
        bool snap = !light.enabled;
        if (changed || snap)
        {
            light.enabled = true;
            light.type = shape == 0 ? LightType.Point : LightType.Spot;
            light.range = range;
            light.intensity = intensity;
            light.spotAngle = angle;
            light.innerSpotAngle = innerAngle;
            light.cookie = shape == 1 ? cookie : null;
            ColorUtility.TryParseHtmlString(tint, out Color color);
            light.color = color;
            light.transform.localPosition = SandboxWorld.Vector(offset);
        }

        Quaternion target = SandboxWorld.Quaternion(rotation);
        light.transform.rotation = snap
            ? target
            : Quaternion.Slerp(light.transform.rotation, target, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
    }

    private void Lighting(Remote remote, int id)
    {
        _states.TryGetValue(id, out var state);
        bool visible = _world.Environment.ShowPlayerLights && state?.Enabled == true;

        if (!visible)
        {
            if (remote.Light)
            {
                remote.Light.enabled = false;
            }

            if (remote.FillLight)
            {
                remote.FillLight.enabled = false;
            }

            return;
        }

        LoadCookies();
        bool changed = !ReferenceEquals(remote.Applied, state);

        if (!remote.Light)
        {
            remote.Light = CreateLight(remote.Root.transform, "NullFrameSharedLight");
        }

        DrawLight(remote.Light, state.Rotation, state.Offset, state.Shape, state.Color, state.Intensity, state.Range, state.Angle, state.InnerAngle,
            _cookies.GetValueOrDefault(state.Tool), changed);
        if (state.Fill is { } fill)
        {
            if (!remote.FillLight)
            {
                remote.FillLight = CreateLight(remote.Root.transform, "NullFrameSharedLightFill");
            }

            DrawLight(
                remote.FillLight,
                fill.Rotation,
                fill.Offset,
                fill.Shape,
                fill.Color,
                fill.Intensity,
                fill.Range,
                fill.Angle,
                fill.InnerAngle,
                null,
                changed);
        }
        else if (remote.FillLight)
        {
            remote.FillLight.enabled = false;
        }

        remote.Applied = state;
    }

    internal void Update()
    {
        SendLocal();
        Camera camera = Camera.main;
        Vector3 listener = camera
            ? camera.transform.position
            : SandboxWorld.Avatar(_world.LocalId)?.transform.position ?? Vector3.zero;
        bool tick = Time.unscaledTime >= _stepAt;

        if (tick)
        {
            _stepAt = Time.unscaledTime + 0.1f;
        }

        HashSet<int> ids = new();
        foreach (RoomPlayer entry in _world.Players)
        {
            if (entry.Id == _world.LocalId)
            {
                continue;
            }

            PlayerNetworkController player = SandboxWorld.Avatar(entry.Id);
            if (!player || !player.Damage || player.Damage.Health <= 0f || _world.Living.IsDown(entry.Id))
            {
                continue;
            }

            float hearing = _world.Environment.FootstepDistance;
            bool lit = _world.Environment.ShowPlayerLights && _states.ContainsKey(entry.Id);
            if (!lit && (hearing <= 0f || Vector3.Distance(player.transform.position, listener) > hearing + 2f))
            {
                continue;
            }

            ids.Add(entry.Id);
            Remote remote = Actor(entry.Id, player);
            PlayerEffects effects = _world.Effects(entry.Id);
            Step(remote, tick, effects.Fly || effects.Ghost ? 0f : hearing);
            Lighting(remote, entry.Id);
        }

        foreach (int id in _remote.Keys.Where(id => !ids.Contains(id)).ToArray())
        {
            _remote[id].Dispose();
            _remote.Remove(id);
        }
    }

    internal void Clear()
    {
        RestoreLocalLights();
        foreach (ModelTint tint in _tints.Values)
        {
            tint.Lit.Clear();
            tint.RestoreUnlit();
        }

        _tints.Clear();
        _colors.Clear();
        foreach (Remote value in _remote.Values)
        {
            value.Dispose();
        }

        _remote.Clear();
        _states.Clear();
        _requests.Clear();
        _cookies.Clear();
        _loadedCookies = false;
        _sent = null;
        _manager = null;
        _mounted = null;
        _tools = Array.Empty<Tool>();
        _scanAt = _sendAt = _repeatAt = _stepAt = _viewScanAt = 0f;
        _viewSpotlights.Clear();
    }
}
