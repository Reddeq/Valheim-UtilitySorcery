using System;
using ReddeqsUtilitySorcery.Dreams;
using UnityEngine;

internal static class DreamEntityIsolationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var first = (Vector3)DreamRegionAllocator.Position(0);
        var second = (Vector3)DreamRegionAllocator.Position(1);
        var last = (Vector3)DreamRegionAllocator.Position(DreamRegionAllocator.Capacity - 1);
        check(DreamEntityIsolation.InDreamSpace(first) && DreamEntityIsolation.InDreamSpace(second)
            && DreamEntityIsolation.InDreamSpace(last),
            "Different reserved regions are isolated without special-casing the local player's slot");
        check(DreamEntityIsolation.InDreamSpace(first + new Vector3(128, -20, 128))
            && DreamEntityIsolation.InDreamSpace(first + new Vector3(-168, 60, -168))
            && DreamEntityIsolation.InDreamSpace(first + new Vector3(168, -52, 168)),
            "A reserved floor and its safety margin are inside the isolation boundary");
        check(!DreamEntityIsolation.InDreamSpace(first + new Vector3(169, 0, 0))
            && !DreamEntityIsolation.InDreamSpace(first + new Vector3(0, 61, 0))
            && !DreamEntityIsolation.InDreamSpace(first + new Vector3(0, -53, 0))
            && !DreamEntityIsolation.InDreamSpace(first + new Vector3(512, 0, 0))
            && !DreamEntityIsolation.InDreamSpace(new Vector3(first.x, 100, first.z)),
            "Unrelated world space and spaces between reserved slots remain unrestricted");
        check(DreamEntityIsolation.Unauthorized(false, false, first)
            && !DreamEntityIsolation.Unauthorized(true, false, first)
            && !DreamEntityIsolation.Unauthorized(false, true, first)
            && !DreamEntityIsolation.Unauthorized(false, false, new Vector3(100, 50, 100)),
            "Players and own dream-stamped creatures are allowed, foreign creatures are not");
        var saved = new Vector3(120, 55, -120);
        var origin = new Vector3(85, 42, -70);
        check(DreamEntityIsolation.TryReturnPoint(saved, origin, out var result) && result == saved,
            "NPC's last ordinary position takes priority over the player's sleep location");
        check(DreamEntityIsolation.TryReturnPoint(first, origin, out result) && result == origin,
            "A trusted ordinary dream origin is used when an NPC lacks its anchor");
        check(!DreamEntityIsolation.TryReturnPoint(first, Vector3.positiveInfinity, out _),
            "Missing anchors cannot cause an unsafe teleport or NPC deletion");
        check(DreamEntityIsolation.RejectPosition(false, false, true, first)
            && !DreamEntityIsolation.RejectPosition(true, false, true, first)
            && !DreamEntityIsolation.RejectPosition(false, true, true, first)
            && !DreamEntityIsolation.RejectPosition(false, false, false, first)
            && !DreamEntityIsolation.RejectPosition(false, false, true, saved),
            "Native ZDO position gate blocks only anchored foreign NPCs, never uninitialized spawns");
        check(!DreamEntityIsolation.ForeignCharacter(null, null),
            "Server evacuation cannot mistakenly treat a missing prefab as a foreign creature");
        DreamEntityIsolation.Clear();
    }
}
