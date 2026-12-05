using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Object;
using Il2CppFishNet.Transporting.Relay;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace NullServers;

internal static class PlayerAmbienceMembers
{
    extension(FPSSoundController controller)
    {
        internal Il2CppSystem.Collections.Generic.List<FPSSoundController.footsteps> SurfaceFootsteps
            => controller.CEFNOILBALH;
        internal Il2CppReferenceArray<AudioClip> FootstepClips => controller.AHHNOPNKAIO;
    }

    extension(WeaponManager manager)
    {
        internal WeaponScript CurrentWeapon => manager.ODBECBKJFKJ;
    }

    extension(Flashlight flashlight)
    {
        internal Light Beam => flashlight.PDJPFMOODKL;
        internal bool IsOn => flashlight.CCPOLNGLBMA;
    }
}

internal static class NetBootstrapMembers
{
    extension(NetBootstrap)
    {
        internal static NetBootstrap Current => NetBootstrap.KDJGMPKBLCC;
    }

    extension(NetBootstrap bootstrap)
    {
        internal NetworkManager Network => bootstrap.BAGELCPFEGH;

        internal bool JoinRoom(string roomId) => bootstrap.FNCNLGKAIHD(roomId);

        internal void LeaveToScene(string scene) => bootstrap.GDGJCFMDFLM(scene);

        internal RoomProperties RoomSettings
        {
            get => bootstrap._DLEAPHLCAHG_k__BackingField;
            set => bootstrap._DLEAPHLCAHG_k__BackingField = value;
        }

        internal string PendingScene
        {
            get => bootstrap.LPKEKPCDPPG;
            set => bootstrap.LPKEKPCDPPG = value;
        }
    }
}

internal static class RoomMenuMembers
{
    extension(RoomMultiplayerMenu)
    {
        internal static RoomMultiplayerMenu Current => RoomMultiplayerMenu.KDJGMPKBLCC;
    }

    extension(RoomMultiplayerMenu menu)
    {
        internal bool IsInitialized => menu.IJMJBJIGAMJ;
        internal string GameMode => menu.ODNOFFHMMLD;
        internal bool IsPaused => menu.BIEMGLGLHGA;
        internal Il2CppSystem.Collections.Generic.List<Il2CppSystem.Collections.Generic.KeyValuePair<PlayerInfo, Text>> PlayerRows
            => menu.FPEIMHIGIJH;
    }
}

internal static class ChatMembers
{
    extension(MultiplayerChat)
    {
        internal static MultiplayerChat Current => MultiplayerChat.JNCDMCFPGFP;
    }

    extension(MultiplayerChat chat)
    {
        internal GUIStyle NameStyle => chat.HKAOFPEJLND;
        internal InputField Input => chat.AFPJEBCBBEF;
        internal Il2CppSystem.Collections.Generic.List<Transform> UiMessages => chat.KECMFHPIHPC;

        internal bool IsTyping
        {
            get => chat.KEEECNNCEJJ;
            set => chat.KEEECNNCEJJ = value;
        }

        internal void AddLocalMessage(
            string sender,
            string message,
            string color) => chat.MPEBKEEMDJF(sender, message, color);
    }
}

internal static class PlayerInfoMembers
{
    extension(PlayerInfo)
    {
        internal static PlayerInfo Local => PlayerInfo.KHFKEICKNIA;
        internal static Il2CppSystem.Collections.Generic.IReadOnlyList<PlayerInfo> InRoom => PlayerInfo.LJAOPPDKLIK;
    }

    extension(PlayerInfo player)
    {
        internal int ClientId => player.BNEOJPPEFKM;
        internal string Nickname => player.PCGAKCJGMPB;
        internal string Team => player.LDFBIBPNHGM;
        internal int Kills => player.DGBNLGICAGP;
        internal int Deaths => player.PKFNCHEENLH;

        internal void SetTeam(string team) => player.DNLPLNKOKCD(team);

        internal void ResetScore() => player.JMOIBODMBJK();
    }
}

internal static class GameMembers
{
    extension(FPScontroller movement)
    {
        internal CharacterController Controller => movement.GDNFJHHELFD;
        internal FPScontroller.FPScontrollerMovement Movement => movement.JJCOFCDEKPA;
        internal FPScontroller.FPScontrollerJumping Jumping => movement.CCMPMFKGFML;

        internal bool Running => movement.NONLFECNELC;

        internal bool Grounded
        {
            get => movement.IOJNJNMOECL;
            set => movement.IOJNJNMOECL = value;
        }

        internal bool Prone
        {
            get => movement.HMDLMIDEGMO;
            set => movement.HMDLMIDEGMO = value;
        }
    }

    extension(SyncCustomization sync)
    {
        internal Il2CppSystem.Collections.Generic.List<Transform> Hats => sync.BOELLHKDKNM;
        internal Transform HatRoot => sync.EDCOPLGMGMN;
        internal Transform AccentRoot => sync.BFKPKBMIHCL;
        internal bool SkinsDisabled => sync.DCANBPNBKHN;
        internal bool FromLegacyReplay => sync.IFGCKJCCKOP;
        internal MeshRenderer Head => sync.HMLEDIMLCNO;
        internal MeshRenderer SkinHead => sync.GGFFEEEJOIB;
        internal SkinnedMeshRenderer Body => sync.EBOCIFKNIHM;
        internal SkinnedMeshRenderer LeftArm => sync.KNAIBPEEEEA;
        internal SkinnedMeshRenderer RightArm => sync.LKHNJDABPNP;
        internal SkinnedMeshRenderer LeftLeg => sync.CDIEGLGBHPD;
        internal SkinnedMeshRenderer RightLeg => sync.JCDGJMBMKAA;

        internal int HatId
        {
            get => sync.MJMKIDBHCBK;
            set => sync.MJMKIDBHCBK = value;
        }

        internal Vector3 FurColor
        {
            get => sync.OGGGIEFGAEI;
            set => sync.OGGGIEFGAEI = value;
        }

        internal string SkinData
        {
            get => sync.DBIELILJPBB;
            set => sync.DBIELILJPBB = value;
        }

        internal void SendAppearance(
            int hat,
            Vector3 furColor,
            string skinData) => sync.DCAGKFFHMMB(hat, furColor, skinData);
    }

    extension(CharacterCustomization customization)
    {
        internal Il2CppSystem.Collections.Generic.List<CharacterCustomization.hat> Hats => customization.BOELLHKDKNM;
        internal Transform HatRoot => customization.EDCOPLGMGMN;
        internal Transform PreviewModel => customization.BFKPKBMIHCL;
        internal Transform OriginalPreviewModel => customization.OAJPBCEJJHF;

        internal bool PreviewOpen => customization.GMBIJLPJLNE?.activeInHierarchy == true || customization.JPFBABIPENE?.activeInHierarchy == true ||
            customization.NLEHKMDKBDH?.activeInHierarchy == true || customization.PPPBCJFAFCA?.activeInHierarchy == true;

        internal IEnumerable<CharacterCustomization.hat> AllHats
        {
            get
            {
                foreach (var list in new[] { customization.BOELLHKDKNM, customization.MLFKBLDMJEI })
                {
                    if (list == null)
                    {
                        continue;
                    }

                    foreach (CharacterCustomization.hat hat in list)
                    {
                        yield return hat;
                    }
                }

                if (customization.GBOMMJIAEDM == null)
                {
                    yield break;
                }

                foreach (CharacterCustomization.hatList group in customization.GBOMMJIAEDM)
                {
                    if (group?.hat == null)
                    {
                        continue;
                    }

                    foreach (CharacterCustomization.hat hat in group.hat)
                    {
                        yield return hat;
                    }
                }
            }
        }
    }

    extension(PlayerNetworkController player)
    {
        internal RoomMultiplayerMenu RoomMenu
        {
            get => player.HGPADGLENMI;
            set => player.HGPADGLENMI = value;
        }

        internal TheatreSync Theatre
        {
            get => player.BPOOIBJAKDF;
            set => player.BPOOIBJAKDF = value;
        }

        internal Vector3 TargetPosition
        {
            get => player.NONANCLLAIH;
            set => player.NONANCLLAIH = value;
        }

        internal PlayerDamage Damage => player.PLJLMLNEJPH;
        internal string Team => player.FHJBABPHGPC;
        internal Transform WeaponRoot => player.JJDJKIMNAKO;
        internal Transform Model => player.LKCPJHMABLG;
        internal string MovementAnimation => player.FEPIAJMMNCG;

        internal string DisplayName
        {
            get => player.HMKEFOECPFH;
            set => player.HMKEFOECPFH = value;
        }

        internal bool HasNameColor
        {
            get => player.IBNADLODJFB;
            set => player.IBNADLODJFB = value;
        }

        internal Color NameColor
        {
            get => player.PMGPNHDIHKP;
            set => player.PMGPNHDIHKP = value;
        }
    }

    extension(PlayerDamage damage)
    {
        internal float Health
        {
            get => damage.MKIONEGFBAH;
            set => damage.MKIONEGFBAH = value;
        }

        internal float MaxHealth
        {
            get => damage.hp;
            set => damage.hp = value;
        }

        internal RectTransform HealthBar => damage.NIIDCIPBNCC;
        internal Transform RagdollPrefab => damage.BPBKGJNOBDJ;

        internal void TakeDamage(float amount, PlayerInfo attacker) => damage.ACGICCAKIJN(amount, attacker);
    }

    extension(Bot bot)
    {
        internal float Health
        {
            get => bot.MKIONEGFBAH;
            set => bot.MKIONEGFBAH = value;
        }

        internal float MaxHealth
        {
            get => bot.EANILLJBEGJ;
            set => bot.EANILLJBEGJ = value;
        }

        internal float Damage
        {
            get => bot.KFGGOMCGCJB;
            set => bot.KFGGOMCGCJB = value;
        }

        internal float Speed
        {
            get => bot.CDOHNFIBOLJ;
            set => bot.CDOHNFIBOLJ = value;
        }

        internal float AttackRange
        {
            get => bot.GCGCHJIBMIN;
            set => bot.GCGCHJIBMIN = value;
        }

        internal Transform RagdollPrefab => bot.JLCPNAECJKP;

        internal void SetTeam(int team) => bot.GMCODIDMLDG(team);
    }

    extension(BossBot boss)
    {
        internal float Health
        {
            get => boss.MKIONEGFBAH;
            set => boss.MKIONEGFBAH = value;
        }

        internal float MaxHealth
        {
            get => boss.EANILLJBEGJ;
            set => boss.EANILLJBEGJ = value;
        }

        internal float Damage
        {
            get => boss.KFGGOMCGCJB;
            set => boss.KFGGOMCGCJB = value;
        }

        internal float Speed
        {
            get => boss.CDOHNFIBOLJ;
            set => boss.CDOHNFIBOLJ = value;
        }

        internal float RunSpeed
        {
            get => boss.HOJGMOPEJII;
            set => boss.HOJGMOPEJII = value;
        }

        internal float AttackRange
        {
            get => boss.GCGCHJIBMIN;
            set => boss.GCGCHJIBMIN = value;
        }

        internal Transform RagdollPrefab => boss.JLCPNAECJKP;

        internal void SetTeam(int team) => boss.GMCODIDMLDG(team);
    }

    extension(CustardBot bot)
    {
        internal float Damage
        {
            get => bot.KFGGOMCGCJB; set => bot.KFGGOMCGCJB = value;
        }

        internal float Speed
        {
            get => bot.CDOHNFIBOLJ; set => bot.CDOHNFIBOLJ = value;
        }

        internal float AttackRange
        {
            get => bot.GCGCHJIBMIN; set => bot.GCGCHJIBMIN = value;
        }

        internal Transform Target
        {
            get => bot.MCFAJLDIIJA; set => bot.MCFAJLDIIJA = value;
        }
    }

    extension(PlayerMonster monster)
    {
        internal Vector3 TargetPosition
        {
            get => monster.NONANCLLAIH;
            set => monster.NONANCLLAIH = value;
        }

        internal float Health
        {
            get => monster.currentHp; set => monster.currentHp = value;
        }

        internal int Damage
        {
            get => monster.CGGKKPPKMJE; set => monster.CGGKKPPKMJE = value;
        }
    }

    extension(Volume volume)
    {
        internal Il2CppSystem.Collections.Generic.List<Volume.catagory> Categories => volume.APEDBHJJOFI;
        internal Il2CppSystem.Collections.Generic.List<RectTransform> CategoryButtons => volume.ABNHCCJLLDP;
        internal RectTransform Panel => volume.OAMGNACLAKF;
        internal RectTransform ButtonTemplate => volume.JFDAFNNCNND;
        internal Text InfoText => volume.KBBHOJBIEMA;

        internal int NpcLimit
        {
            get => volume.PPMDDEMKAOP;
            set => volume.PPMDDEMKAOP = value;
        }

        internal Il2CppFishNet.Object.Synchronizing.SyncVar<int> ConsoleState => volume.ALNKPCBFEEN;
    }

    extension(LobbyMenu lobby)
    {
        internal GUISkin Skin => lobby.PALDMNMILEH;
        internal string RoomName => lobby.OMJOHLFCJFE;
        internal string BackCaption => lobby.PDDBPONODIO;
        internal string JoinCaption => lobby.NLIIBBHNBEB;

        internal bool IsHosting
        {
            get => lobby.EPEDGPHKEBE;
            set => lobby.EPEDGPHKEBE = value;
        }

        internal bool IsModeListOpen => lobby.NKHLGJIAPAO;
        internal bool IsCreatingRoom => lobby.GOGDMEBCFGE;
        internal Il2CppSystem.Collections.Generic.List<RelayRoomInfo> Rooms => lobby.DJMGNMBLJIN;
        internal Il2CppSystem.Collections.Generic.List<LobbyMenu.AllModes> Modes => lobby.JJJOMLNKNIK;

        internal void JoinRoom(string roomId) => lobby.AMPJHBPADGP(roomId);

        internal void DrawCreationMenu() => lobby.OCNIHLKDICG();

        internal void ClearRoomLists()
        {
            lobby.NAEICHELAJP?.Clear();
            lobby.Rooms?.Clear();
        }

        internal bool IsSolo => lobby.BJKEDLMLOIE;
        internal Il2CppSystem.Collections.Generic.List<LobbyMenu.AllMaps> S2MapSource => lobby.CKLIOPKHPDK;

        internal Il2CppSystem.Collections.Generic.List<LobbyMenu.AllMaps> ActiveMaps
        {
            get => lobby.JFGIDJJFCGH;
            set => lobby.JFGIDJJFCGH = value;
        }

        internal int MapTab
        {
            get => lobby.MOFALPAGEEO;
            set => lobby.MOFALPAGEEO = value;
        }

        internal int MapIndex
        {
            get => lobby.KOBMKONDHAE;
            set => lobby.KOBMKONDHAE = value;
        }

        internal void RebuildMapList() => lobby.PLPFFPEGLOA();

        internal IEnumerable<LobbyMenu.AllMaps> MapEntries
        {
            get
            {
                foreach (var list in new[] { lobby.JFGIDJJFCGH, lobby.CJCBDCNGPIJ, lobby.CKLIOPKHPDK, lobby.PDFJCBOLFEK })
                {
                    if (list == null)
                    {
                        continue;
                    }

                    foreach (LobbyMenu.AllMaps map in list)
                    {
                        yield return map;
                    }
                }
            }
        }
    }

    extension(MainMenu menu)
    {
        internal void PreparePrivateLobby()
        {
            if (menu.OIOLFNMKCKI)
            {
                menu.OIOLFNMKCKI.SetActive(false);
            }

            if (menu.BHFAOLBPKAE)
            {
                menu.BHFAOLBPKAE.SetActive(false);
            }

            if (menu.DFHFGNIKFGH)
            {
                menu.DFHFGNIKFGH.SetActive(false);
            }

            if (menu.LOIADNODOBJ)
            {
                menu.LOIADNODOBJ.SetActive(false);
            }

            if (menu.IJODFEBGNDK)
            {
                menu.IJODFEBGNDK.SetActive(false);
            }

            menu.HJFHLJGPNLC?.SetActive(true);
        }

        internal GameObject ServerPanel => menu.LOIADNODOBJ;
        internal GameObject LobbyObject => menu.HJFHLJGPNLC;
        internal GameObject UpdateManagerObject => menu.IJODFEBGNDK;
        internal UpdaterV2 Updater => menu.IOEAKCIONOO;
    }

    extension(UpdaterV2 updater)
    {
        internal Il2CppSystem.Collections.Generic.List<UpdaterV2.serverInfo> Servers
        {
            get => updater.LOIADNODOBJ;
            set => updater.LOIADNODOBJ = value;
        }
    }

    extension(CheckForUpdatesManager manager)
    {
        internal Il2CppReferenceArray<Text> ServerLabels => manager.BNPJIFNJBAP;

        internal void RefreshServers() => manager.MLPAOMICJMA();
    }

    extension(RagdollMode ragdoll)
    {
        internal MecanimControl Mecanim => ragdoll.OOFOFEGKKFE;
        internal Il2CppReferenceArray<SkinnedMeshRenderer> VisualRenderers => ragdoll.LKCPJHMABLG;
        internal Il2CppReferenceArray<SkinnedMeshRenderer> PhysicalRenderers => ragdoll.ELMNBMKEGJE;
    }

    extension(DeadBot corpse)
    {
        internal MecanimControl Mecanim => corpse.BIOGLFJLMGJ;
        internal Il2CppStringArray DeathAnimations => corpse.DOFHLPNJOMC;
        internal float DestroyDelay => corpse.NMFHMLLOENJ;
    }

    extension(WaitForDestroy timer)
    {
        internal float Delay => timer.KMGLINGCMGH;
    }

    extension(MecanimControl mecanim)
    {
        internal void Play(string animation, float blend) => mecanim.LIMIBGOPFAO(animation, blend);
    }

    extension(DrawPlayerName label)
    {
        internal PlayerNetworkController Player => label.MBKEPGGMCNJ;

        internal bool EnemyMarker
        {
            get => label.LBILKNHCDEI;
            set => label.LBILKNHCDEI = value;
        }

        internal string DisplayName
        {
            get => label.HMKEFOECPFH;
            set => label.HMKEFOECPFH = value;
        }
    }

    extension(WeaponScript weapon)
    {
        internal float HipFireFov
        {
            get => weapon.PFIPOJPGIJI;
            set => weapon.PFIPOJPGIJI = value;
        }

        internal FPScontroller PlayerController => weapon.JPMIDJPJOOC;
        internal Vector3 RestPosition => weapon.FFKJHDIOJMN;
        internal WeaponScript.MachineGun Automatic => weapon.LJJGKJNOPDC;
        internal WeaponScript.shotGun Shotgun => weapon.CKGFDDNOBAC;
        internal WeaponScript.GrenadeLauncher Launcher => weapon.HABEGOINILE;
        internal WeaponScript.Knife Melee => weapon.PNNJPNCALLE;
        internal WeaponScript.cameraRecoil RecoilSettings => weapon.FLEOIKIOBAL;

        internal bool SingleFire
        {
            get => weapon.LGMIFAEDONB;
            set => weapon.LGMIFAEDONB = value;
        }
    }

    extension(UI_Button button)
    {
        internal Volume Volume => button.NLDNLNEMIOA;
    }

    extension(CreditsLoader loader)
    {
        internal UnityEngine.UI.Text Label => loader.ELALKNHJCAF;
    }
}

internal static class FeedGuard
{
    internal static void ResetRound()
    {
        if (CJCPMBJGLHH.EFKPNMIMGAA != null)
        {
            CJCPMBJGLHH.BAHIAEPLEOB();
        }
    }
}

internal static class RoomPropertiesMembers
{
    extension(RoomProperties)
    {
        internal static RoomProperties Parse(string data) => RoomProperties.MCEEJKCAHIH(data);
    }
}

internal static class NetworkSpawner
{
    internal static NetworkObject Spawn(
        string resource,
        Vector3 position,
        Quaternion rotation,
        NetworkConnection owner = null) =>
        MDNMJDICGBE.NKGHAKILAOB(resource, position, rotation, owner);

    internal static void Despawn(GameObject target) => MDNMJDICGBE.NOILIFNDFFM(target);
}
