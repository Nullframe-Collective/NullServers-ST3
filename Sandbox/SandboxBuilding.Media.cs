using NullServers.Network;

namespace NullServers.Sandbox;

internal sealed partial class SandboxBuilding
{
    private string PrepareMedia(int sender, bool admin, ref BuildingObject state)
    {
        MediaDevice kind = MediaSettings.Kind(state.Asset);
        if (kind == MediaDevice.None)
        {
            return state.Media == null ? null : "Select a camera or monitor.";
        }

        MediaSettings requested = state.Media ?? new MediaSettings();
        if (State(state.Id) == null
            && _objects.Values.Count(item => MediaSettings.Kind(item.State.Asset) == kind) >= (kind == MediaDevice.Monitor
                ? 32
                : 8))
        {
            return "Media limit reached: 8 cameras and 32 monitors per room.";
        }

        if (kind == MediaDevice.Monitor
            && requested.Source > 0
            && MediaSettings.Kind(State(requested.Source)?.Asset) != MediaDevice.Camera)
        {
            return "Enter the id of a camera in this room, or 0 for the first camera.";
        }

        state = state with
        {
            Media = requested
        };
        return null;
    }
}
