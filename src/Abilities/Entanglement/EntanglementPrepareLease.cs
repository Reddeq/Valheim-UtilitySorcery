using System;
using System.Globalization;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // A temporary pre-commit reservation. Unlike the persistent world journal,
    // expiration is safe here: no item has been consumed or created yet.
    internal readonly struct EntanglementPrepareLease
    {
        internal readonly Guid Operation;
        internal readonly long Server, Until;
        internal static readonly long Lifetime = TimeSpan.FromSeconds(10).Ticks;
        internal EntanglementPrepareLease(Guid operation, long server, long until)
        { Operation = operation; Server = server; Until = until; }
        internal bool Fresh(long now) => Operation != Guid.Empty && Server != 0 && now > 0
            && Until > now && Until - now <= Lifetime;
        internal string Encode() => string.Join("|", Operation.ToString("N"),
            Server.ToString(CultureInfo.InvariantCulture), Until.ToString(CultureInfo.InvariantCulture));
        internal static bool TryParse(string value, out EntanglementPrepareLease lease)
        {
            lease = default;
            if (string.IsNullOrEmpty(value) || value.Length > 96) return false;
            var parts = value.Split('|');
            if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var id)
                || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var server)
                || !long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var until)
                || id == Guid.Empty || server == 0) return false;
            lease = new EntanglementPrepareLease(id, server, until);
            return true;
        }

        internal static long Now => ZNet.instance ? ZNet.instance.GetTime().Ticks : 0;
        internal static bool Read(ZDO zdo, out EntanglementPrepareLease lease)
        {
            lease = default;
            return zdo != null && TryParse(zdo.GetString(SorceryZdoKeys.Entanglement.WorldPrepare, ""), out lease)
                && lease.Fresh(Now);
        }
        internal static bool Matches(ZDO zdo, Guid operation, long server) =>
            Read(zdo, out var lease) && lease.Operation == operation && lease.Server == server;
        internal static bool RevisionReady(long owner, long server, long revision, long prepared) =>
            server != 0 && owner == server && prepared >= 0 && revision >= prepared;

        // Only the exact source's prepare callback can yield to the server.
        // Never allow a generic ownership override while a reservation exists.
        [ThreadStatic] private static ZDO transferring;
        [ThreadStatic] private static long destination;
        internal static bool AuthorizedTransfer(ZDO zdo, long peer) =>
            ReferenceEquals(transferring, zdo) && destination == peer;
        internal static void Yield(ZDO zdo, long server)
        {
            var previous = transferring; var oldDestination = destination;
            transferring = zdo; destination = server;
            try { TelekinesisNetworkObject.SetOwner(zdo, server); }
            finally { transferring = previous; destination = oldDestination; }
        }
        internal static void Release(ZDO zdo, Guid id)
        {
            if (zdo == null || !zdo.IsValid() || !zdo.IsOwner()
                || !TryParse(zdo.GetString(SorceryZdoKeys.Entanglement.WorldPrepare, ""), out var lease)
                || lease.Operation != id) return;
            zdo.Set(SorceryZdoKeys.Entanglement.WorldPrepare, "");
            ZDOMan.instance.ForceSendZDO(zdo.m_uid);
        }
    }
}
