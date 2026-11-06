using System;
using System.Collections.Generic;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamMarkerYawChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog=DreamSpawnPointCatalog.Current;
        var marker=catalog.Markers("forestcrypt_new_Burialchamber05")
            .Single(m=>m.id=="marker_725b154a04e14efc8b97ed8e388bc72f");
        // Model the extended intermediate observed in the game's yaw rejection:
        // remainder < 360, followed by the final float store producing 360.
        double rotated=((double)marker.yaw+270d)%360d;
        check(rotated<360d && (float)rotated==360f,"Reported authored angle reproduces rounding to the invalid 360 endpoint");
        check(DreamSpawnPointCatalog.NormalizeYaw(rotated)==0f,"Extended remainder wraps to zero before storage as float");
        double boundary=360d-1d/65536d,delta=1d/1048576d;
        check(DreamSpawnPointCatalog.NormalizeYaw(boundary-delta)==359.999969482421875f
            && DreamSpawnPointCatalog.NormalizeYaw(boundary)==0f && DreamSpawnPointCatalog.NormalizeYaw(boundary+delta)==0f,
            "Float rounding boundary preserves the last valid angle and wraps the interval rounding to 360");
        check(new[]{0d,360d,720d,-360d}.All(a=>DreamSpawnPointCatalog.NormalizeYaw(a)==0f)
            && DreamSpawnPointCatalog.NormalizeYaw(-90d)==270f && DreamSpawnPointCatalog.NormalizeYaw(382.5d)==22.5f,
            "Whole turns, negative angles and fractional angles retain their orientation");
        check(float.IsNaN(DreamSpawnPointCatalog.NormalizeYaw(double.NaN))
            && float.IsNaN(DreamSpawnPointCatalog.NormalizeYaw(double.PositiveInfinity)),"Normalization does not disguise nonfinite input as a valid angle");
        string before=catalog.Fingerprint;
        for(int turn=0;turn<4;turn++)
        {
            bool valid=true;
            foreach(var room in catalog.rooms)
            {
                var layout=new DreamFloorLayout {rooms=new List<DreamPlacement> {new DreamPlacement {room=room.id,turn=turn}}};
                foreach(DreamMarkerType kind in Enum.GetValues(typeof(DreamMarkerType)))
                    valid &= catalog.Points(layout,kind).All(p=>DreamPoint.FiniteValue(p.yaw) && p.yaw>=0 && p.yaw<360);
            }
            check(valid,"All authored types, rooms and shelves have valid stored yaw at quarter turn "+turn);
        }
        check(catalog.Fingerprint==before && marker.yaw==89.99999f,"Rotation never rewrites authored values or the marker revision");
    }
}
