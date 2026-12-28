using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Admin: builds a saved template as a real, floating shuttle in front of the caller. One at a time: the next takes the
    /// last one away.
    /// </summary>
    public class ShuttleCommand : Command
    {
        /// <summary>Open space left between the caller and the shuttle, metres.</summary>
        private const float Gap = 2f;

        private static readonly IReadOnlyList<CommandParameter> Declared = new[] { P.Rest("template") };

        private ShuttleGrid _launched;

        public override string Name => "shuttle";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Float a saved template in front of you as a shuttle of its own; face open space";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "SHUTTLE_SMALL";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (PeerGuard.RefuseOnClient(this)) return CommandResult.Error("only the server runs this");
            Entity entity = context.CallerEntity;
            if (entity == null)
            {
                return CommandResult.Error("you have no body to launch a shuttle in front of");
            }

            string name = args.Text("template");
            TileGroup template = TileGroupStore.Load(name);
            if (template == null)
            {
                return CommandResult.Error($"there is no template called \"{name}\"");
            }

            if (_launched != null)
            {
                _launched.ServerDespawn();
            }

            Transform body = entity.transform;
            Vector3 middle = body.position + (body.forward * (Gap + (((Vector2)template.size).magnitude / 2f)));
            _launched = ShuttleBuilder.Build(template, new Vector3(middle.x, 0f, middle.z), out int missing);
            if (_launched == null)
            {
                return CommandResult.Error("the shuttle couldn't be made");
            }

            string without = missing > 0 ? $", without {missing} objects the game no longer has" : string.Empty;
            return CommandResult.Success($"{template.name} floats at {middle.x:0}, {middle.z:0}{without}");
        }
    }
}
