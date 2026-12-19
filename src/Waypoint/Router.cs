using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;

namespace Waypoint
{
    // The destinations on the wheel.
    public enum DestinationKind { ClosestExit, Ship, MainEntrance, Teammate, ClosestLoot }

    public class Destination
    {
        public DestinationKind Kind;
        public PlayerControllerB Teammate;   // Teammate only
        public string TeammateName;          // who it was when picked: the game reuses player objects per lobby slot
        public GrabbableObject LootItem;     // ClosestLoot: locked to one item once picked, so the line doesn't flicker

        public static Destination Of(DestinationKind kind) => new Destination { Kind = kind };
        public static Destination OfTeammate(PlayerControllerB p) =>
            new Destination { Kind = DestinationKind.Teammate, Teammate = p, TeammateName = p != null ? p.playerUsername : null };
    }

    // The result of planning a route from where the local player stands.
    public class Route
    {
        public bool Found;
        public string Label;
        public string Problem;               // why there is no route, when Found is false
        public float Distance;               // total walking metres, through a door if the target is on the other side
        public bool Approximate;             // part of it is a straight line because the NavMesh had a gap
        public List<Vector3> Leg = new List<Vector3>();  // the walkable part of the first leg (drawn solid)
        public Vector3? GapEnd;              // the first leg's end, if the NavMesh stopped short of it (drawn faint)
        public Vector3 Goal;                 // the final destination
        public bool GoalInside;

        public string DistanceText()
        {
            if (!Found) return "—";
            return (Approximate ? "~" : "") + Mathf.RoundToInt(Distance) + " m";
        }
    }

    internal class Door
    {
        public EntranceTeleport Script;
        public int Id;
        public bool Outside;                 // isEntranceToBuilding: this door stands outside the facility
        public Vector3 Pos => Script.entrancePoint != null ? Script.entrancePoint.position : Script.transform.position;
    }

    internal static class Router
    {
        private const float SampleRadius = 5f;
        private static NavMeshPath _path;

        private static List<Door> _doors = new List<Door>();
        private static float _doorsAt = -999f;
        private static List<GrabbableObject> _items = new List<GrabbableObject>();
        private static float _itemsAt = -999f;

        // ---------- walking ----------

        internal struct Walk
        {
            public bool Complete;
            public float Length;
            public List<Vector3> Corners;
            public Vector3 End;
        }

        // Walking distance from a to b on the NavMesh. When the NavMesh can't join them,
        // the missing part is counted as a straight line and Complete is false.
        internal static Walk WalkBetween(Vector3 a, Vector3 b)
        {
            if (_path == null) _path = new NavMeshPath();
            var w = new Walk { Corners = new List<Vector3>(), End = b };

            if (!NavMesh.SamplePosition(a, out var ha, SampleRadius, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(b, out var hb, SampleRadius, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, _path) ||
                _path.status == NavMeshPathStatus.PathInvalid || _path.corners.Length == 0)
            {
                w.Corners.Add(a);
                w.Length = Vector3.Distance(a, b);
                w.Complete = false;
                return w;
            }

            var corners = _path.corners;
            w.Corners.AddRange(corners);
            for (int i = 1; i < corners.Length; i++) w.Length += Vector3.Distance(corners[i - 1], corners[i]);
            w.Length += Vector3.Distance(a, corners[0]);
            w.Length += Vector3.Distance(corners[corners.Length - 1], b);
            // A partial path ends where the NavMesh runs out; anything short of SampleRadius is just the snap.
            w.Complete = _path.status == NavMeshPathStatus.PathComplete
                         && Vector3.Distance(corners[corners.Length - 1], b) <= SampleRadius;
            return w;
        }

        // ---------- the facility doors ----------

        internal static List<Door> Doors()
        {
            if (Time.time - _doorsAt > 3f || _doors.Any(d => d.Script == null))
            {
                // Only real doors count. Mimics fake doors are their own MimicDoor objects, not EntranceTeleports,
                // so they should never be targets. Not yet confirmed in the game.
                _doors = Object.FindObjectsOfType<EntranceTeleport>()
                    .Select(e => new Door { Script = e, Id = e.entranceId, Outside = e.isEntranceToBuilding })
                    .ToList();
                _doorsAt = Time.time;
            }
            return _doors;
        }

        private static Door Pair(Door d) => Doors().FirstOrDefault(o => o.Id == d.Id && o.Outside != d.Outside);

        // ---------- routes ----------

        // Plan a route to a position. If it's on the other side of the facility walls, go through
        // whichever door pair gives the shortest total walk, and draw only the leg to that door.
        // nearDoors: optional cache of walks from `from` to each door on your side. Ranking many loot items
        // from the same spot shares it, so those walks are worked out once instead of once per item.
        internal static Route To(Vector3 goal, bool goalInside, Vector3 from, bool fromInside, string label,
            Dictionary<Door, Walk> nearDoors = null)
        {
            var r = new Route { Label = label, Goal = goal, GoalInside = goalInside };

            if (goalInside == fromInside)
            {
                var w = WalkBetween(from, goal);
                Fill(r, w, w.Length, !w.Complete);
                return r;
            }

            Walk best = default;
            float bestTotal = float.MaxValue;
            bool bestApprox = false;
            foreach (var near in Doors().Where(d => d.Outside == !fromInside))
            {
                var far = Pair(near);
                if (far == null) continue;
                Walk w1;
                if (nearDoors == null || !nearDoors.TryGetValue(near, out w1))
                {
                    w1 = WalkBetween(from, near.Pos);
                    if (nearDoors != null) nearDoors[near] = w1;
                }
                var w2 = WalkBetween(far.Pos, goal);
                float total = w1.Length + w2.Length;
                if (total < bestTotal)
                {
                    best = w1;
                    bestTotal = total;
                    bestApprox = !w1.Complete || !w2.Complete;
                }
            }

            if (bestTotal == float.MaxValue)
            {
                r.Found = false;
                r.Problem = "no door found";
                return r;
            }
            Fill(r, best, bestTotal, bestApprox);
            return r;
        }

        private static void Fill(Route r, Walk w, float distance, bool approximate)
        {
            r.Found = true;
            r.Distance = distance;
            r.Approximate = approximate;
            r.Leg = w.Corners;
            r.GapEnd = w.Complete ? (Vector3?)null : w.End;
        }

        internal static Route Resolve(Destination d, PlayerControllerB me)
        {
            Vector3 from = me.transform.position;
            bool inside = me.isInsideFactory;

            switch (d.Kind)
            {
                case DestinationKind.ClosestExit:
                {
                    // Inside: the closest way out. Outside: the closest way in. Both by walking distance.
                    string label = inside ? "Closest exit" : "Closest entrance";
                    Route best = null;
                    foreach (var door in Doors().Where(x => x.Outside == !inside))
                    {
                        var r = To(door.Pos, inside, from, inside, label);
                        if (best == null || r.Distance < best.Distance) best = r;
                    }
                    return best ?? NotFound(label, "no doors on this moon");
                }

                case DestinationKind.MainEntrance:
                {
                    var main = Doors().FirstOrDefault(x => x.Id == 0 && x.Outside == !inside);
                    return main == null
                        ? NotFound("Main entrance", "no main entrance found")
                        : To(main.Pos, inside, from, inside, "Main entrance");
                }

                case DestinationKind.Ship:
                {
                    var ship = ShipPoint();
                    return ship == null
                        ? NotFound("Ship", "ship not found")
                        : To(ship.Value, false, from, inside, "Ship");
                }

                case DestinationKind.Teammate:
                {
                    var p = d.Teammate;
                    string name = d.TeammateName ?? (p != null ? p.playerUsername : "Teammate");
                    if (p == null || (!p.isPlayerControlled && !p.isPlayerDead))
                        return NotFound(name, "not in the game");
                    // Someone else took their lobby slot: don't silently follow the new player.
                    if (d.TeammateName != null && p.playerUsername != d.TeammateName)
                        return NotFound(name, "left the game");
                    // Dead with no body (eaten, for example), or a body the game has hidden: either way it would be a stale spot.
                    if (p.isPlayerDead && (p.deadBody == null || !p.deadBody.gameObject.activeInHierarchy))
                        return NotFound(name, "no body");
                    return To(TeammatePoint(p), p.isInsideFactory, from, inside, name);
                }

                case DestinationKind.ClosestLoot:
                {
                    if (d.LootItem == null || !IsFreeLoot(d.LootItem)) d.LootItem = PickLoot(me);
                    if (d.LootItem == null) return NotFound("Closest loot", "no loot left inside");
                    var item = d.LootItem;
                    string name = item.itemProperties != null ? item.itemProperties.itemName : "Loot";
                    return To(item.transform.position, true, from, inside, name);
                }
            }
            return NotFound("?", "unknown destination");
        }

        private static Route NotFound(string label, string why) => new Route { Found = false, Label = label, Problem = why };

        internal static Vector3? ShipPoint()
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return null;
            if (sor.shipDoorNode != null) return sor.shipDoorNode.position;
            if (sor.middleOfShipNode != null) return sor.middleOfShipNode.position;
            return sor.elevatorTransform != null ? sor.elevatorTransform.position : (Vector3?)null;
        }

        internal static Vector3 TeammatePoint(PlayerControllerB p)
        {
            if (p.isPlayerDead && p.deadBody != null) return p.deadBody.transform.position;
            return p.transform.position;
        }

        internal static List<PlayerControllerB> Teammates(PlayerControllerB me)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            if (all == null) return new List<PlayerControllerB>();
            // Big lobby mods grow allPlayerScripts, so this list grows with them.
            return all.Where(p => p != null && p != me && (p.isPlayerControlled || p.isPlayerDead)).ToList();
        }

        // ---------- loot ----------

        // Inside the facility only, skipping held items and items on the ship.
        internal static bool IsFreeLoot(GrabbableObject g)
        {
            return g != null && g.itemProperties != null && g.itemProperties.isScrap
                   && !g.isHeld && !g.isPocketed && !g.isInShipRoom && !g.isInElevator
                   && g.isInFactory && !g.deactivated;
        }

        private static GrabbableObject PickLoot(PlayerControllerB me)
        {
            var ranked = RankLoot(me);
            return ranked.Count > 0 ? ranked[0].Item : null;
        }

        internal class LootPick
        {
            public GrabbableObject Item;
            public Route Route;
            public string Name => Item != null && Item.itemProperties != null ? Item.itemProperties.itemName : "Loot";
        }

        // The free loot nearest to you, sorted by walking distance. Only the nearest LootCandidates items
        // (by straight line) are walked, which keeps this cheap enough to run about once a second.
        internal static List<LootPick> RankLoot(PlayerControllerB me)
        {
            if (Time.time - _itemsAt > 2f)
            {
                _items = Object.FindObjectsOfType<GrabbableObject>().ToList();
                _itemsAt = Time.time;
            }
            Vector3 from = me.transform.position;
            bool inside = me.isInsideFactory;
            var nearDoors = new Dictionary<Door, Walk>();
            return _items.Where(IsFreeLoot)
                .OrderBy(g => Vector3.SqrMagnitude(g.transform.position - from))
                .Take(Mathf.Max(2, Plugin.Settings.LootCandidates.Value))
                .Select(g => new LootPick { Item = g, Route = To(g.transform.position, true, from, inside, "", nearDoors) })
                .Where(x => x.Route.Found)
                .OrderBy(x => x.Route.Distance)
                .ToList();
        }

        // The loot ring: the closest item, plus the next item nearer and further than the one
        // you're heading to now. With no loot picked yet, Further is the second-closest.
        internal static void LootChoices(PlayerControllerB me, GrabbableObject current, List<LootPick> ranked,
            out LootPick closest, out LootPick nearer, out LootPick further)
        {
            closest = ranked.Count > 0 ? ranked[0] : null;
            nearer = further = null;
            if (ranked.Count == 0) return;

            int idx = current != null ? ranked.FindIndex(x => x.Item == current) : -1;
            if (idx >= 0)
            {
                if (idx > 0) nearer = ranked[idx - 1];
                if (idx + 1 < ranked.Count) further = ranked[idx + 1];
            }
            else if (current != null && IsFreeLoot(current))
            {
                // Heading to an item outside the checked set: compare by its own walking distance.
                var r = To(current.transform.position, true, me.transform.position, me.isInsideFactory, "");
                nearer = ranked.LastOrDefault(x => x.Route.Distance < r.Distance);
                further = ranked.FirstOrDefault(x => x.Route.Distance > r.Distance);
            }
            else if (ranked.Count > 1)
            {
                further = ranked[1];
            }
        }
    }
}
