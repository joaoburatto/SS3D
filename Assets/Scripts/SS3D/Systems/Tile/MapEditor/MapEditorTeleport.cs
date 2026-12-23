using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Client;
using FishNet.Managing.Server;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The map editor's "teleport player here": T over a tile, or the button in the view tools for the middle of the view,
    /// puts the builder's body (or ghost) on that tile and leaves the editor open. The server checks that the sender has the
    /// editor open and passes <see cref="MapEditorPermissions"/>, and that a body can stand on the tile (a subfloor and no
    /// wall). Made by itself when play starts and talks in broadcasts, as <see cref="MapEditorSubSystem"/> is at its size
    /// cap (like <see cref="ObjectSettings.MapEditorObjectSettingsServer"/>).
    /// </summary>
    [AddComponentMenu("")]
    public sealed class MapEditorTeleport : MonoBehaviour, ISessionScoped
    {
        public const string NotEditingMessage = "Open the map editor to teleport.";
        public const string NoBodyMessage = "You have no body to teleport.";
        public const string NoFloorMessage = "Nothing to stand on there.";

        private ServerManager _serverManager;
        private ClientManager _clientManager;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Ensure()
        {
            if (!UnityEngine.Application.isPlaying)
                return;

            GameObject holder = new("Map Editor Teleport") { hideFlags = HideFlags.HideInHierarchy };
            SessionScope.KeepAcrossScenes(holder, typeof(MapEditorTeleport));
            holder.AddComponent<MapEditorTeleport>();
        }

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Empty;

        /// <summary>Lets go of the session's managers; <see cref="Update"/> binds the next one's.</summary>
        int ISessionScoped.ResetScopedState()
        {
            UnbindServer();
            UnbindClient();
            return 0;
        }

        private void Awake() => SessionScope.Register(this);

        /// <summary>Client: teleport to the tile in the middle of the editor's view (the button; the cursor is on it).</summary>
        public static void RequestAtViewCentre()
        {
            if (!SubSystems.TryGet(out MapEditorSubSystem editor) || !editor.IsActive || editor.PickCamera == null)
                return;

            Ray ray = editor.PickCamera.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            if (new Plane(Vector3.up, 0f).Raycast(ray, out float hit) && hit > 0f)
                Request(ray.GetPoint(hit));
        }

        /// <summary>
        /// Server: puts <paramref name="conn"/>'s body on <paramref name="cell"/>. Returns why it was refused, or null when it
        /// went through.
        /// </summary>
        public static string ServerTeleport(NetworkConnection conn, Vector2Int cell)
        {
            if (conn == null || !MapEditorPermissions.TryAuthorize(conn)
                || !SubSystems.TryGet(out MapEditorSubSystem editor) || !editor.SetupTracker.IsEditing(conn.ClientId))
                return NotEditingMessage;

            if (!SubSystems.TryGet(out EntitySubSystem entities)
                || !(entities.TryGetSpawnedEntity(conn, out Entity entity) || entities.TryGetOwnedEntity(conn, out entity))
                || entity == null)
                return NoBodyMessage;

            Vector3 floor = new(cell.x, 0f, cell.y);
            GameObject body = entity.gameObject;
            if (body.TryGetComponent(out HumanoidGhostController ghost))
            {
                ghost.ServerTeleport(GhostJumpRules.Landing(floor, false));
                return null;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null
                || !AreaBoundaryEvaluator.IsWalkable(tiles.QueryService, tiles.QueryService.WorldToTile(floor, tiles.CurrentMap.MapId)))
                return NoFloorMessage;

            Transform root = body.transform;
            BodyMover.ServerTeleport(body, new Vector3(cell.x, root.position.y, cell.y), root.rotation);
            return null;
        }

        private static void Request(Vector3 point)
        {
            ClientManager client = InstanceFinder.ClientManager;
            if (client == null || !client.Started)
                return;

            client.Broadcast(new MapEditorTeleportRequest { Cell = new Vector2Int(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.z)) });
        }

        private static void HandleRequest(NetworkConnection conn, MapEditorTeleportRequest request, Channel channel)
        {
            string refusal = ServerTeleport(conn, request.Cell);
            conn?.Broadcast(new MapEditorTeleportReply { Refusal = refusal ?? string.Empty });
        }

        private static void HandleReply(MapEditorTeleportReply reply, Channel channel)
        {
            if (!string.IsNullOrEmpty(reply.Refusal) && SubSystems.TryGet(out MapEditorSubSystem editor))
                editor.ShowLocalToast(reply.Refusal);
        }

        private void Update()
        {
            // InstanceFinder logs and rescans the scenes on every miss, and this runs each frame.
            if (NetworkManager.Instances.Count == 0)
                return;

            Bind();
            ReadKey();
        }

        private void ReadKey()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.tKey.wasPressedThisFrame || InputInterface.IsCapturingText)
                return;

            if (!SubSystems.TryGet(out MapEditorSubSystem editor) || !editor.IsActive || editor.MouseOverUI)
                return;

            Request(TileHelper.GetPointedPosition(true, editor.PickCamera));
        }

        private void Bind()
        {
            ServerManager server = InstanceFinder.ServerManager;
            if (server != null && server != _serverManager)
            {
                UnbindServer();
                _serverManager = server;
                _serverManager.RegisterBroadcast<MapEditorTeleportRequest>(HandleRequest);
            }

            ClientManager client = InstanceFinder.ClientManager;
            if (client != null && client != _clientManager)
            {
                UnbindClient();
                _clientManager = client;
                _clientManager.RegisterBroadcast<MapEditorTeleportReply>(HandleReply);
            }
        }

        private void OnDestroy()
        {
            SessionScope.Unregister(this);
            UnbindServer();
            UnbindClient();
        }

        private void UnbindServer()
        {
            if (_serverManager == null)
                return;

            _serverManager.UnregisterBroadcast<MapEditorTeleportRequest>(HandleRequest);
            _serverManager = null;
        }

        private void UnbindClient()
        {
            if (_clientManager == null)
                return;

            _clientManager.UnregisterBroadcast<MapEditorTeleportReply>(HandleReply);
            _clientManager = null;
        }
    }
}
