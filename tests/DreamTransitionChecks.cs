using System;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamTransitionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        // Only the public seed from the log is used; no player inventory or save
        // is embedded in this regression. Exercise the actual Advance operation.
        var run=DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v12");
        run.seed=-586851749;run.floor=1;run.state=DreamRunState.Active;
        DreamRunRules.Advance(run,DreamCodec.Copy(run.character),run.checkpoint+1);
        DreamPersistence.ValidateRun(run);
        check(run.floor==2 && run.seed==1788333054 && run.content.enemies.Count>=2
            && run.state==DreamRunState.Entering,"Reported transition seed advances through real planning, allocation and save validation");
        var content=DreamCodec.Copy(run.content);foreach(var enemy in content.enemies)enemy.dead=true;
        DreamFloorContent.Validate(content,run.layout);
        check(content.enemies.All(e=>e.dead),"Transition validation preserves dead entries instead of requiring living replacements");
        void Rejected(Action<DreamFloorContent> mutation,string reason)
        {
            var invalid=DreamCodec.Copy(run.content);mutation(invalid);
            try{DreamEnemyCatalog.ValidateSaved(invalid,run.layout);}
            catch(InvalidDataException e)
            {
                check(e.Message.Contains("reason="+reason) && e.Message.Contains("seed=1788333054")
                    && e.Message.Contains("floor=2") && e.Message.Contains("markerHash="+run.layout.spawnPointHash),
                    "Rejected enemy data identifies its invariant and exact floor: "+reason);
                return;
            }
            throw new Exception("Invalid enemy data accepted: "+reason);
        }
        Rejected(c=>c.enemies.Clear(),"minimum");
        Rejected(c=>c.enemies[0].room=run.layout.spawnRoom,"start-room");
        Rejected(c=>c.enemies[1].id=c.enemies[0].id,"duplicate-id");
        Rejected(c=>c.enemies[0].yaw=float.NaN,"yaw");
        Rejected(c=>c.enemies[0].yaw=360f,"yaw");
        Rejected(c=>c.enemies[0].position=DreamFloorPlanner.P(float.NaN,0,0),"position=");
    }
}
