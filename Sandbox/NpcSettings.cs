using System.Text.Json;
using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Object;
using Il2CppInterop.Runtime;
using NullServers.Additional;
using NullServers.Network;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace NullServers.Sandbox;

internal sealed class NpcSettings
{
    private sealed record Original(Component Npc, float Health, float Damage, float Speed, float RunSpeed, float Range,
        Vector3 Scale, bool Enabled, float Turn, float Acceleration, float Stop, float Radius, int Team, bool ControllerEnabled, float Forward, float Sideways, float Backwards);

    private static NpcSettings _instance;
    private readonly SandboxWorld _world;
    private readonly Dictionary<PlayerCommand, float> _all = new();
    private readonly Dictionary<int, Original> _originals = new();
    private readonly Dictionary<int, NpcState> _states = new();
    private readonly Dictionary<int, float> _collectSpeeds = new();
    private readonly Dictionary<IntPtr, (Animator Animator, float Speed)> _animations = new();
    private readonly HashSet<int> _seen = new();
    private readonly HashSet<int> _pending = new();
    private float _scanAt;
    private NpcState _global = new(-1);
    private readonly Dictionary<int, float> _monsterHealth = new();
    private readonly Dictionary<int, PlayerMonster> _ownedMonsters = new();
    private readonly Dictionary<int, NpcTexture> _textures = new();

    internal NpcSettings(SandboxWorld world)
    {
        _instance = this;
        _world = world;
    }

    internal static bool Handles(PlayerCommand action) => action is PlayerCommand.NpcHealth or PlayerCommand.NpcDamage or
        PlayerCommand.NpcSpeed or PlayerCommand.NpcRange or PlayerCommand.NpcReset or PlayerCommand.NpcScale or PlayerCommand.NpcFreeze or
        PlayerCommand.NpcTeam or PlayerCommand.NpcTurnSpeed or PlayerCommand.NpcAcceleration or PlayerCommand.NpcStoppingDistance or PlayerCommand.NpcRadius or PlayerCommand.NpcTexture;

    internal static string Limits(PlayerCommand action, float value)
    {
        if (!float.IsFinite(value))
        {
            return "Enter a finite NPC setting.";
        }

        return action switch
        {
            PlayerCommand.NpcHealth when value <= 0f => "NPC health must be positive.",
            PlayerCommand.NpcTeam
                or PlayerCommand.NpcFreeze
                or PlayerCommand.NpcTexture when value is not (0f or 1f) => "Choose an NPC team or ON/OFF.",
            _ when value < 0f
                || !new NpcState(0).Change(action, value).Valid => "NPC setting is outside the supported range.",
            _ => null
        };
    }

    internal string Execute(SandboxCommand command)
    {
        string error = Limits(command.Action, command.Value);
        if (error != null)
        {
            return error;
        }

        if (command.Action == PlayerCommand.NpcTexture && !ValidTexture(command.Text))
        {
            return "Use a direct public PNG, JPEG or GIF image URL, up to 512 characters.";
        }

        bool all = command.Action == PlayerCommand.NpcTexture ? command.Value == 1f : command.Text == "all";
        Component[] targets = Living().Where(npc => all || Id(npc) == command.Target).ToArray();
        if (!all && targets.Length == 0)
        {
            return "This NPC is gone.";
        }

        if (!all && targets[0].TryCast<PlayerMonster>() && Navigation(command.Action))
        {
            return "Navigation settings apply to AI bots. Use health, damage, speed, size and freeze for a playable monster.";
        }

        if (!all && command.Action == PlayerCommand.NpcHealth && targets[0].TryCast<CustardBot>())
        {
            return "Collect AI has no native health pool.";
        }

        if (all)
        {
            if (command.Action == PlayerCommand.NpcReset)
            {
                _all.Clear();
            }
            else
            {
                _all[command.Action] = command.Value;
            }
        }

        if (all)
        {
            _global = _global.Change(command.Action, command.Value, command.Text);
            _world.Send(_world.Message(SandboxKind.NpcState) with
            {
                Data = JsonSerializer.Serialize(_global)
            });
        }

        foreach (Component npc in targets)
        {
            if (npc.TryCast<PlayerMonster>() && Navigation(command.Action))
            {
                continue;
            }

            Apply(npc, command.Action, command.Value, command.Text);
        }

        return null;
    }

    internal void Clear()
    {
        foreach (var value in _animations.Values)
        {
            if (value.Animator)
            {
                value.Animator.speed = value.Speed;
            }
        }

        foreach (NpcTexture texture in _textures.Values)
        {
            texture.Dispose();
        }

        _textures.Clear();
        _animations.Clear();
        _all.Clear();
        _originals.Clear();
        _states.Clear();
        _collectSpeeds.Clear();
        _seen.Clear();
        _pending.Clear();
        _monsterHealth.Clear();
        _ownedMonsters.Clear();
        _global = new NpcState(-1);
    }

    internal void Update()
    {
        foreach (NpcTexture texture in _textures.Values)
        {
            texture.Update();
        }

        foreach (var pair in _ownedMonsters.ToArray())
        {
            if (!pair.Value || pair.Value.Health <= 0f)
            {
                _ownedMonsters.Remove(pair.Key);
                continue;
            }

            if (_states.TryGetValue(pair.Key, out var state) && _originals.TryGetValue(pair.Key, out var original))
            {
                ApplyMovement(pair.Value, state, original);
            }
        }

        if (Time.unscaledTime < _scanAt)
        {
            return;
        }

        _scanAt = Time.unscaledTime + 0.5f;
        Component[] actors = Living().ToArray();
        HashSet<int> ids = actors.Select(Id).ToHashSet();

        foreach (Component npc in actors)
        {
            int id = Id(npc);
            if (npc.TryCast<PlayerMonster>())
            {
                Remember(npc);
            }

            if (_pending.Remove(id) && _states.TryGetValue(id, out var received))
            {
                ApplyVisual(npc, received);
            }

            if (!_world.IsHost || !_seen.Add(id))
            {
                continue;
            }

            foreach (var option in _all)
            {
                if (npc.TryCast<PlayerMonster>() && Navigation(option.Key))
                {
                    continue;
                }

                Apply(npc, option.Key, option.Value, option.Key == PlayerCommand.NpcTexture ? _global.Texture : null);
            }
        }

        foreach (int id in _seen.Union(_originals.Keys).Where(id => !ids.Contains(id)).ToArray())
        {
            _seen.Remove(id);
            _originals.Remove(id);
            _states.Remove(id);
            _collectSpeeds.Remove(id);
            _monsterHealth.Remove(id);
            _ownedMonsters.Remove(id);

            if (_textures.Remove(id, out var texture))
            {
                texture.Dispose();
            }
        }
    }

    internal void Snapshot(NetworkConnection connection)
    {
        _world.Queue(_world.Message(SandboxKind.NpcState) with
        {
            Data = JsonSerializer.Serialize(_global)
        }, connection);
        foreach (NpcState state in _states.Values)
        {
            _world.Queue(_world.Message(SandboxKind.NpcState) with
            {
                Data = JsonSerializer.Serialize(state)
            }, connection);
        }
    }

    internal void Receive(string json)
    {
        NpcState state = JsonPacket.Read<NpcState>(json, 4096);
        if (state?.Valid != true)
        {
            return;
        }

        if (state.Id == -1)
        {
            _global = state;
            return;
        }

        _states[state.Id] = state;
        Component npc = Living().FirstOrDefault(npc => Id(npc) == state.Id);

        if (npc)
        {
            ApplyVisual(npc, state);
        }
        else if (_pending.Count < 512)
        {
            _pending.Add(state.Id);
        }
    }

    internal static void ApplyHealth(SandboxCommand command)
    {
        foreach (Component npc in Living().Where(npc => Id(npc) == command.Target))
        {
            SetHealth(npc, command.Value);
        }
    }

    internal static int Aimed()
    {
        Camera camera = Camera.main;
        if (!camera)
        {
            return -1;
        }

        Ray ray = new(camera.transform.position, camera.transform.forward);
        foreach (RaycastHit hit in Physics.RaycastAll(
            ray,
            120f,
            ~((1 << 9) | (1 << 5)),
            QueryTriggerInteraction.Collide).OrderBy(hit => hit.distance))
        {
            Transform node = hit.transform;
            if (!node)
            {
                continue;
            }

            Component npc = FromTransform(node);

            if (npc)
            {
                NetworkBehaviour network = npc.Cast<NetworkBehaviour>();
                if (network.IsOwner)
                {
                    continue;
                }

                return Id(npc);
            }

            PlayerNetworkController self = node.GetComponentInParent(Il2CppType.Of<PlayerNetworkController>())?.Cast<PlayerNetworkController>();
            if (self && self.IsOwner)
            {
                continue;
            }

            if (!hit.collider.isTrigger)
            {
                break;
            }
        }

        return -1;
    }

    private static Component FromTransform(Transform node)
    {
        foreach (var type in new[] { Il2CppType.Of<Bot>(), Il2CppType.Of<BossBot>(), Il2CppType.Of<CustardBot>(), Il2CppType.Of<PlayerMonster>() })
        {
            Component npc = node.GetComponentInParent(type);
            if (npc)
            {
                return npc;
            }
        }

        return null;
    }

    internal static int OwnMonster() => Object.FindObjectsOfType<PlayerMonster>().FirstOrDefault(value => value.IsOwner
        && value.Health > 0f)?.NetworkObject.ObjectId ?? -1;

    internal static bool Playable(int id) => Living().Any(npc => Id(npc) == id && npc.TryCast<PlayerMonster>());

    internal static IEnumerable<(int Id, string Name)> Targets() => Living().Select(npc => (Id(npc), npc.name.Replace(
        "(Clone)",
        "").Trim()));

    private static FPScontroller Controller(Component npc) => npc.GetComponentInChildren(
        Il2CppType.Of<FPScontroller>(),
        true)?.Cast<FPScontroller>();

    internal static float Value(PlayerCommand action, int id, bool all, float fallback)
    {
        NpcSettings settings = _instance;
        if (settings == null)
        {
            return fallback;
        }

        if (all)
        {
            return settings._global.Value(action, fallback);
        }

        Component npc = Living().FirstOrDefault(value => Id(value) == id);
        if (!npc)
        {
            return fallback;
        }

        float native = NativeValue(npc, action, fallback);
        return settings._states.TryGetValue(id, out var state) ? state.Value(action, native) : native;
    }

    private static float NativeValue(Component npc, PlayerCommand action, float fallback)
    {
        Bot bot = npc.TryCast<Bot>();
        BossBot boss = npc.TryCast<BossBot>();
        CustardBot collect = npc.TryCast<CustardBot>();
        PlayerMonster monster = npc.TryCast<PlayerMonster>();
        FPScontroller controller = monster ? Controller(npc) : null;
        NavMeshAgent agent = npc.GetComponent<NavMeshAgent>();
        return action switch
        {
            PlayerCommand.NpcHealth when bot => bot.MaxHealth,
            PlayerCommand.NpcHealth when boss => boss.MaxHealth,
            PlayerCommand.NpcHealth when monster => _instance?._originals.GetValueOrDefault(Id(monster))?.Health
                ?? monster.Health,
            PlayerCommand.NpcDamage when bot => bot.Damage,
            PlayerCommand.NpcDamage when boss => boss.Damage,
            PlayerCommand.NpcDamage when collect => collect.Damage,
            PlayerCommand.NpcDamage when monster => monster.Damage,
            PlayerCommand.NpcSpeed when bot => bot.Speed,
            PlayerCommand.NpcSpeed when boss => boss.Speed,
            PlayerCommand.NpcSpeed when collect => collect.Speed,
            PlayerCommand.NpcSpeed when controller => controller.Movement?.WalkSpeedNow ?? fallback,
            PlayerCommand.NpcRange when bot => bot.AttackRange,
            PlayerCommand.NpcRange when boss => boss.AttackRange,
            PlayerCommand.NpcRange when collect => collect.AttackRange,
            PlayerCommand.NpcTurnSpeed when agent => agent.angularSpeed,
            PlayerCommand.NpcAcceleration when agent => agent.acceleration,
            PlayerCommand.NpcStoppingDistance when agent => agent.stoppingDistance,
            PlayerCommand.NpcRadius when agent => agent.radius,
            _ => fallback
        };
    }

    private Original Remember(Component npc)
    {
        int id = Id(npc);
        if (_originals.TryGetValue(id, out var old) && old.Npc == npc)
        {
            return old;
        }

        Bot bot = npc.TryCast<Bot>();
        BossBot boss = npc.TryCast<BossBot>();
        CustardBot collect = npc.TryCast<CustardBot>();
        PlayerMonster monster = npc.TryCast<PlayerMonster>();
        FPScontroller controller = monster ? Controller(npc) : null;
        NavMeshAgent agent = npc.GetComponent<NavMeshAgent>();
        Transform tag = npc.transform.Find("TeamTag");
        Original original = new(npc, NativeValue(npc, PlayerCommand.NpcHealth, 0f),
            NativeValue(npc, PlayerCommand.NpcDamage, 0f), NativeValue(npc, PlayerCommand.NpcSpeed, 0f),
            boss
                ? boss.RunSpeed
                : controller?.Movement?.RunSpeedNow ?? 0f, NativeValue(
                    npc,
                    PlayerCommand.NpcRange,
                    2.5f), npc.transform.localScale,
            npc.Cast<Behaviour>().enabled, NativeValue(npc, PlayerCommand.NpcTurnSpeed, 120f), NativeValue(
                npc,
                PlayerCommand.NpcAcceleration,
                8f),
            NativeValue(npc, PlayerCommand.NpcStoppingDistance, 0f), NativeValue(npc, PlayerCommand.NpcRadius, 0.5f),
            tag && tag.CompareTag("team1") ? 0 : 1, controller
                && controller.enabled, controller?.Movement?.maxForwardSpeedNow ?? 0f,
            controller?.Movement?.maxSidewaysSpeedNow ?? 0f, controller?.Movement?.maxBackwardsSpeedNow ?? 0f);
        _originals[id] = original;
        return original;
    }

    private void Apply(Component npc, PlayerCommand action, float value, string text = null)
    {
        Original original = Remember(npc);
        int id = Id(npc);
        Bot bot = npc.TryCast<Bot>();
        BossBot boss = npc.TryCast<BossBot>();
        CustardBot collect = npc.TryCast<CustardBot>();
        PlayerMonster monster = npc.TryCast<PlayerMonster>();
        NavMeshAgent agent = npc.GetComponent<NavMeshAgent>();
        NpcState state = _states.GetValueOrDefault(id) ?? new NpcState(id, Team: original.Team, Health: monster
            ? original.Health
            : 0f);

        state = state.Change(action, value, text);
        switch (action)
        {
            case PlayerCommand.NpcHealth:
                if (!collect)
                {
                    state = state with
                    {
                        Health = value
                    };
                }

                break;
            case PlayerCommand.NpcDamage:
                if (bot)
                {
                    bot.Damage = value;
                }
                else if (boss)
                {
                    boss.Damage = value;
                }
                else
                {
                    if (collect)
                    {
                        collect.Damage = value;
                    }
                    else
                    {
                        monster.Damage = Mathf.RoundToInt(value);
                    }
                }

                break;
            case PlayerCommand.NpcSpeed:
                if (bot)
                {
                    bot.Speed = value;
                }
                else if (boss)
                {
                    boss.Speed = value;
                    boss.RunSpeed = original.Speed > 0f ? value * original.RunSpeed / original.Speed : value;
                }
                else
                {
                    if (collect)
                    {
                        collect.Speed = value;
                        _collectSpeeds[id] = value;
                    }
                }

                break;
            case PlayerCommand.NpcRange:
                if (bot)
                {
                    bot.AttackRange = value;
                }
                else if (boss)
                {
                    boss.AttackRange = value;
                }
                else
                {
                    if (collect)
                    {
                        collect.AttackRange = value;
                    }
                }

                break;
            case PlayerCommand.NpcScale:
                state = state with
                {
                    Scale = value
                };
                break;
            case PlayerCommand.NpcFreeze:
                state = state with
                {
                    Frozen = value > 0.5f
                };
                break;
            case PlayerCommand.NpcTeam:
                state = state with
                {
                    Team = (int)value
                };
                if (bot)
                {
                    bot.SetTeam((int)value);
                }
                else if (boss)
                {
                    boss.SetTeam((int)value);
                }
                else
                {
                    if (collect)
                    {
                        collect.Target = null;
                    }
                }

                break;
            case PlayerCommand.NpcTurnSpeed:
                if (agent)
                {
                    agent.angularSpeed = value;
                }

                break;
            case PlayerCommand.NpcAcceleration:
                if (agent)
                {
                    agent.acceleration = value;
                }

                break;
            case PlayerCommand.NpcStoppingDistance:
                if (agent)
                {
                    agent.stoppingDistance = value;
                }

                break;
            case PlayerCommand.NpcRadius:
                if (agent)
                {
                    agent.radius = value;
                }

                break;
            case PlayerCommand.NpcReset:
                _collectSpeeds.Remove(id);
                if (bot)
                {
                    bot.Damage = original.Damage;
                    bot.Speed = original.Speed;
                    bot.AttackRange = original.Range;
                    bot.SetTeam(original.Team);
                }
                else if (boss)
                {
                    boss.Damage = original.Damage;
                    boss.Speed = original.Speed;
                    boss.RunSpeed = original.RunSpeed;
                    boss.AttackRange = original.Range;
                    boss.SetTeam(original.Team);
                }
                else if (collect)
                {
                    collect.Damage = original.Damage;
                    collect.Speed = original.Speed;
                    collect.AttackRange = original.Range;
                    collect.Target = null;
                }
                else
                {
                    monster.Damage = Mathf.RoundToInt(original.Damage);
                }

                if (agent)
                {
                    agent.angularSpeed = original.Turn;
                    agent.acceleration = original.Acceleration;
                    agent.stoppingDistance = original.Stop;
                    agent.radius = original.Radius;
                }

                state = new NpcState(id, Team: original.Team, Health: original.Health, Damage: original.Damage, Speed: original.Speed, AttackRange: original.Range,
                    TurnSpeed: original.Turn, Acceleration: original.Acceleration, StoppingDistance: original.Stop, Radius: original.Radius);
                break;
        }

        _states[id] = state;
        ApplyVisual(npc, state);
        _world.Send(_world.Message(SandboxKind.NpcState) with
        {
            Data = JsonSerializer.Serialize(state)
        });
    }

    private void ApplyVisual(Component npc, NpcState state)
    {
        Original original = Remember(npc);
        SetTexture(npc, state);
        npc.transform.localScale = original.Scale * state.Scale;
        npc.Cast<Behaviour>().enabled = original.Enabled && !state.Frozen;
        PlayerMonster monster = npc.TryCast<PlayerMonster>();

        if (monster)
        {
            if (monster.IsOwner)
            {
                _ownedMonsters[state.Id] = monster;
            }

            ApplyMovement(monster, state, original);
            if (state.Damage >= 0f)
            {
                monster.Damage = Mathf.RoundToInt(state.Damage);
            }

            if (state.Health > 0f && _monsterHealth.GetValueOrDefault(state.Id, original.Health) != state.Health)
            {
                float maximum = _monsterHealth.GetValueOrDefault(state.Id, original.Health);
                monster.Health = Mathf.Max(1f, Mathf.Clamp01(monster.Health / maximum) * state.Health);
                _monsterHealth[state.Id] = state.Health;
            }
        }

        NavMeshAgent agent = npc.GetComponent<NavMeshAgent>();

        if (agent && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = state.Frozen;
        }

        foreach (Animator animator in npc.GetComponentsInChildren<Animator>(true))
        {
            if (!_animations.TryGetValue(animator.Pointer, out var saved))
            {
                saved = (animator, animator.speed);
                _animations[animator.Pointer] = saved;
            }

            animator.speed = state.Frozen ? 0f : saved.Speed;
        }

        Transform tag = npc.transform.Find("TeamTag");
        if (tag && state.Team >= 0)
        {
            tag.tag = state.Team == 0 ? "team1" : "team2";
        }

        if (state.Health > 0f)
        {
            SetHealth(npc, state.Health);
        }
    }

    private static bool ValidTexture(string url) => string.IsNullOrEmpty(url) ||
        Customization.Appearance.ValidUrl(url)
            && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && PublicImage.Allowed(uri);

    internal static string Texture(int id, bool all) => all ? _instance?._global.Texture ?? "" :
        _instance?._states.GetValueOrDefault(id)?.Texture ?? "";

    internal string TextureStatus(int id, bool all)
    {
        string url = Texture(id, all);
        if (string.IsNullOrEmpty(url))
        {
            return "Original NPC textures.";
        }

        string error = AssetsError(url);
        if (error != null)
        {
            return error;
        }

        return _world.Assets.Textures.Get(url)
            ? "Texture loaded. Uses the model's UV layout."
            : "Loading NPC texture...";
    }

    private string AssetsError(string url) => _world.Assets.Textures.ErrorFor(new[] { url });

    private void SetTexture(Component npc, NpcState state)
    {
        if (string.IsNullOrEmpty(state.Texture))
        {
            if (_textures.Remove(state.Id, out var old))
            {
                old.Dispose();
            }

            return;
        }

        if (!_textures.TryGetValue(state.Id, out var texture) || texture.Root != npc.gameObject)
        {
            texture?.Dispose();
            _textures[state.Id] = texture = new NpcTexture(npc.gameObject, _world.Assets.Textures);
        }

        texture.Set(state.Texture);
    }

    internal static bool Navigation(PlayerCommand action) => action is PlayerCommand.NpcRange
        or PlayerCommand.NpcTurnSpeed
        or PlayerCommand.NpcAcceleration
        or PlayerCommand.NpcStoppingDistance
        or PlayerCommand.NpcRadius;

    private static void ApplyMovement(PlayerMonster monster, NpcState state, Original original)
    {
        FPScontroller controller = Controller(monster);
        if (!controller)
        {
            return;
        }

        controller.enabled = original.ControllerEnabled && !state.Frozen;
        if (state.Speed < 0f || controller.Movement == null)
        {
            return;
        }

        float ratio = original.Speed > 0f ? state.Speed / original.Speed : 1f;
        controller.Movement.WalkSpeedNow = state.Speed;
        controller.Movement.RunSpeedNow = original.Speed > 0f
            ? state.Speed * original.RunSpeed / original.Speed
            : state.Speed;
        controller.Movement.maxForwardSpeedNow = original.Forward * ratio;
        controller.Movement.maxSidewaysSpeedNow = original.Sideways * ratio;
        controller.Movement.maxBackwardsSpeedNow = original.Backwards * ratio;
    }

    private static void SetHealth(Component npc, float value)
    {
        Bot bot = npc.TryCast<Bot>();
        BossBot boss = npc.TryCast<BossBot>();
        if (!bot && !boss)
        {
            return;
        }

        float maximum = bot ? bot.MaxHealth : boss.MaxHealth;
        float health = bot ? bot.Health : boss.Health;
        float share = maximum > 0f ? Mathf.Clamp01(health / maximum) : 1f;
        if (bot)
        {
            bot.MaxHealth = value;
            bot.Health = Mathf.Max(1f, value * share);
        }
        else
        {
            boss.MaxHealth = value;
            boss.Health = Mathf.Max(1f, value * share);
        }
    }

    internal static void AfterCollectUpdate(CustardBot npc)
    {
        if (_instance?._world.Active != true || !_instance._world.IsHost || !npc || !npc.NetworkObject ||
            !_instance._collectSpeeds.TryGetValue(npc.NetworkObject.ObjectId, out float speed))
        {
            return;
        }

        NavMeshAgent agent = npc.GetComponent<NavMeshAgent>();
        if (agent)
        {
            agent.speed = speed;
        }
    }

    internal static void BeforeCollectSearch(CustardBot npc, ref string tag)
    {
        if (_instance?._world.Active == true
            && tag == "team1"
            && _instance._states.TryGetValue(npc.NetworkObject.ObjectId, out var state)
            && state.Team == 0)
        {
            tag = "team2";
        }
    }

    private static int Id(Component npc) => npc.Cast<NetworkBehaviour>().NetworkObject.ObjectId;

    private static IEnumerable<Component> Living()
    {
        foreach (Bot bot in Object.FindObjectsOfType<Bot>())
        {
            if (bot && bot.NetworkObject && bot.Health > 0f)
            {
                yield return bot;
            }
        }

        foreach (BossBot boss in Object.FindObjectsOfType<BossBot>())
        {
            if (boss && boss.NetworkObject && boss.Health > 0f)
            {
                yield return boss;
            }
        }

        foreach (PlayerMonster monster in Object.FindObjectsOfType<PlayerMonster>())
        {
            if (monster && monster.NetworkObject && monster.Health > 0f)
            {
                yield return monster;
            }
        }

        foreach (CustardBot collect in Object.FindObjectsOfType<CustardBot>())
        {
            if (collect && collect.NetworkObject)
            {
                yield return collect;
            }
        }
    }
}
