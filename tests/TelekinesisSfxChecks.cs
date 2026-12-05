using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;

internal static class TelekinesisSfxChecks
{
    internal static void Run(Action<bool,string> check)
    {
        Routing(check);
        Recall(check);
        Payment(check);
        BudgetsAndEnvelopes(check);
        Registry(check);
        Isolation(check);
    }
    private static void Routing(Action<bool,string> check)
    {
        var state = new AbilitySfxState();
        var id = Guid.NewGuid();
        SfxCommand Send(AbilityEffectKind kind, Guid operation) => state.Receive(kind,AbilityIds.Telekinesis,operation);
        check(Send(AbilityEffectKind.Grabbed,id)==SfxCommand.Hold && Send(AbilityEffectKind.Grabbed,id)==SfxCommand.None,
            "SFX: confirmed grab starts one loop; repeated hold callbacks do not restart it");
        check(Send(AbilityEffectKind.Failed,id)==SfxCommand.Feedback,
            "SFX: rejected ordinary throw produces feedback without a hold-stop command or Impulse");
        check(Send(AbilityEffectKind.Thrown,id)==SfxCommand.Launch && Send(AbilityEffectKind.Thrown,id)==SfxCommand.None,
            "SFX: successful ordinary throw produces exactly one launch");
        check(Send(AbilityEffectKind.QuickThrown,id)==SfxCommand.None,
            "SFX: same transaction cannot play ordinary and quick launch together");
        id=Guid.NewGuid();
        check(Send(AbilityEffectKind.QuickPreparing,id)==SfxCommand.Prepare
            && Send(AbilityEffectKind.QuickThrown,id)==SfxCommand.Launch,
            "SFX: confirmed Quick Throw preparation transitions directly to one Impulse");
        check(Send(AbilityEffectKind.QuickPreparing,id)==SfxCommand.None,
            "SFX: late preparation callback cannot reopen a launched loop");
        id=Guid.NewGuid();
        check(Send(AbilityEffectKind.QuickPreparing,id)==SfxCommand.Prepare
            && Send(AbilityEffectKind.Failed,id)==SfxCommand.Feedback
            && Send(AbilityEffectKind.Interrupted,id)==SfxCommand.Interrupt,
            "SFX: denied Quick Throw stops preparation and never receives a launch command");
        check(Send(AbilityEffectKind.QuickThrown,Guid.NewGuid())==SfxCommand.Launch,
            "SFX: successful Quick Throw without lift still produces Impulse");
        check(Send(AbilityEffectKind.Released,Guid.NewGuid())==SfxCommand.Release,
            "SFX: ordinary release requests the slower fade without another sound");
        check(state.Receive(AbilityEffectKind.Thrown,AbilityIds.Shift,Guid.NewGuid())==SfxCommand.None,
            "SFX: unrelated abilities retain their own audio");
        check(AbilitySfxState.Sound(AbilityEffectKind.Grabbed)==SorceryAudioIds.TelekinesisLoop
            && AbilitySfxState.Sound(AbilityEffectKind.Thrown)==SorceryAudioIds.TelekinesisThrow
            && AbilitySfxState.Sound(AbilityEffectKind.Released)==null,
            "SFX: normal Telekinesis uses the supplied hum/Impulse only, without the old grab/release sounds");
        state.Clear();
        check(Send(AbilityEffectKind.Thrown,id)==SfxCommand.Launch,"SFX: character/shutdown reset releases cosmetic receipts");
    }
    private static void Recall(Action<bool,string> check)
    {
        var events = new List<AbilityEffectKind>();
        var effects = new RecallEffectEvents(events.Add);
        effects.Cancel(); effects.Start();
        check(events.Count==0,"SFX: outbound/delay cancellation never starts Recall audio or catch");
        effects=new RecallEffectEvents(events.Add);
        var phase=new RecallState(); phase.MoveTo(RecallPhase.Landed);
        if(phase.MoveTo(RecallPhase.Returning))effects.Start();
        effects.Start();
        check(events.SequenceEqual(new[]{AbilityEffectKind.RecallReturnStarted}),
            "SFX: Landed to Returning starts one flight, independent of repeated callbacks");
        effects.BeginTransfer();
        var inventory=false;var world=true;
        var committed=RecallTransferTransaction.Execute(()=>world=false,()=>{inventory=true;return true;},()=>inventory,
            ()=>world=true,()=>effects.Cancel(),_=>throw new Exception("Unexpected transaction error"),()=>{});
        check(committed&&inventory&&!world&&events.Count==1,
            "SFX: native world destruction inside successful transfer defers cosmetic cancellation until commit");
        effects.Transferred(committed); effects.Cancel(); effects.Transferred(true);
        check(events.SequenceEqual(new[]{AbilityEffectKind.RecallReturnStarted,AbilityEffectKind.RecallCaught}),
            "SFX: committed real-item transfer catches once; cleanup Cancel cannot replace/duplicate it");
        events.Clear(); effects=new RecallEffectEvents(events.Add); effects.Start();effects.BeginTransfer();
        inventory=false;world=true;
        committed=RecallTransferTransaction.Execute(()=>world=false,()=>false,()=>false,
            ()=>world=true,()=>{},_=>{},()=>{});
        effects.Transferred(committed);effects.Cancel();
        check(!committed&&world&&!inventory&&events.SequenceEqual(new[]{AbilityEffectKind.RecallReturnStarted,AbilityEffectKind.RecallCancelled}),
            "SFX: full inventory/failed insertion cancels flight, restores world item and never catches");
        events.Clear(); effects=new RecallEffectEvents(events.Add); effects.Start();effects.Cancel();effects.Cancel();
        check(events.Count==2&&events[1]==AbilityEffectKind.RecallCancelled,
            "SFX: death/teleport/ownership/item/modifier/disconnect cancellation emits one stop and no catch");
        events.Clear(); effects=new RecallEffectEvents(events.Add);effects.Start();effects.BeginTransfer();
        try
        {
            var success=false;
            try { throw new InvalidOperationException("transfer failed"); }
            finally { effects.Transferred(success); }
        }
        catch(InvalidOperationException) { effects.Cancel(); }
        check(events.Count==2&&events[1]==AbilityEffectKind.RecallCancelled,
            "SFX: exceptional transfer ends flight without inventing a catch");
        var state=new AbilitySfxState();var first=Guid.NewGuid();var second=Guid.NewGuid();
        check(state.Receive(AbilityEffectKind.RecallReturnStarted,AbilityIds.Telekinesis,first)==SfxCommand.RecallStart
            && state.Receive(AbilityEffectKind.RecallReturnStarted,AbilityIds.Telekinesis,second)==SfxCommand.RecallStart,
            "SFX: simultaneous Recall operations have independent identities");
        check(state.Receive(AbilityEffectKind.RecallCancelled,AbilityIds.Telekinesis,first)==SfxCommand.RecallCancel
            && state.Receive(AbilityEffectKind.RecallCaught,AbilityIds.Telekinesis,first)==SfxCommand.None
            && state.Receive(AbilityEffectKind.RecallCaught,AbilityIds.Telekinesis,second)==SfxCommand.RecallCaught
            && state.Receive(AbilityEffectKind.RecallCaught,AbilityIds.Telekinesis,second)==SfxCommand.None,
            "SFX: cancelling one Recall cannot catch it or consume another operation's catch");
        check(state.Receive(AbilityEffectKind.RecallReturnStarted,AbilityIds.Telekinesis,second)==SfxCommand.None,
            "SFX: late Recall start cannot reopen a completed flight");
        var voices=new RecallSfxSlots(AbilitySFXController.RecallVoices);
        var ids=Enumerable.Range(0,5).Select(_=>Guid.NewGuid()).ToArray();
        check(voices.Acquire(ids[0])==0&&voices.Acquire(ids[1])==1&&voices.Acquire(ids[2])==2&&voices.Acquire(ids[3])==3,
            "SFX: four parallel Recall flights acquire independent fixed sources");
        check(voices.Acquire(ids[4])==-1&&voices.Acquire(ids[0])==-1,
            "SFX: Recall pool refuses overflow and duplicate voices instead of stacking sources");
        voices.Release(ids[1]);
        check(voices.Find(ids[0])==0&&voices.Find(ids[1])==-1&&voices.Find(ids[2])==2&&voices.Acquire(ids[4])==1,
            "SFX: completed/cancelled Recall releases only its own source for reuse");
    }
    private static void Payment(Action<bool,string> check)
    {
        var state=new AbilitySfxState();var payment=new ImpulsePayment();var id=Guid.NewGuid();
        var concentration=20f;var sounds=0;
        void Enhance(ImpulsePayment receipt, bool fail=false)
        {
            var committed=receipt.TryApply(10,()=>concentration,cost=>concentration-=cost,cost=>concentration+=cost,
                ()=>{if(fail)throw new InvalidOperationException("rollback");},()=>{});
            if(committed&&state.Receive(AbilityEffectKind.ImpulseCommitted,AbilityIds.Telekinesis,id)==SfxCommand.Feedback)sounds++;
        }
        Enhance(payment); Enhance(payment);
        check(sounds==1&&concentration==10,"SFX: actual Impulse payment receipt confirms one sound and suppresses repeated Setup");
        concentration=9;Enhance(new ImpulsePayment());
        check(sounds==1&&concentration==9,"SFX: insufficient Concentration cannot emit a confirmed Impulse");
        concentration=20;
        try { Enhance(new ImpulsePayment(),true); } catch(InvalidOperationException) { }
        check(sounds==1&&concentration==20,"SFX: rolled-back Impulse never sounds and preserves refunded resources");
    }
    private static void BudgetsAndEnvelopes(Action<bool,string> check)
    {
        var pool=new SfxVoiceBudget(AbilitySFXController.ActionVoices);
        var slots=new HashSet<int>();
        for(var i=0;i<AbilitySFXController.ActionVoices;i++)slots.Add(pool.Acquire(0,4));
        check(slots.Count==6&&pool.Acquire(0,4)==0,"SFX: six simultaneous actions retain their tails; overflow replaces only the oldest action");
        for(var i=0;i<1000;i++)slots.Add(pool.Acquire(0,4));
        check(slots.Count==6,"SFX: rapid repeated throws have a fixed bounded source budget");
        var catches=new SfxVoiceBudget(AbilitySFXController.CatchVoices);
        check(catches.Acquire(0,0.44)==0&&catches.Acquire(0,0.44)==1&&catches.Acquire(0.45,0.44)==0,
            "SFX: catches have an independent pool and reuse finished voices");
        var gain=new SfxGain();gain.To(1,0.12f);
        check(Math.Abs(gain.Tick(0.06f)-0.5f)<0.001f&&Math.Abs(gain.Tick(0.06f)-1)<0.001f,
            "SFX: hold fade-in reaches full envelope in 120 ms");
        gain.To(0,0.12f);gain.Tick(0.03f);var before=gain.Value;gain.To(0,0.035f);
        check(gain.Value==before&&gain.Tick(0.035f)==0,"SFX: interrupted fade accelerates from current gain without a jump");
        gain.Clear();gain.To(1,0.08f);gain.Tick(0.08f);gain.To(0,0.04f);
        check(gain.Tick(0.04f)==0,"SFX: cancelled preparation/Recall gain reaches silence, ready to release its source");
        check(Math.Abs(RecallAudioTiming.Offset(2.68f,0.2f)-2.36f)<0.001f,
            "SFX: near Recall seeks into the original clip so its climax arrives near catch");
        check(RecallAudioTiming.NeedsBed(2.68f,10)&&!RecallAudioTiming.NeedsBed(2.68f,1),
            "SFX: long Recall sustains its quiet bed then enters the recorded crescendo");
        check(RecallAudioTiming.BedGain(RecallAudioTiming.QuietStart)==0
            &&RecallAudioTiming.BedGain(RecallAudioTiming.QuietEnd)==0&&RecallAudioTiming.BedGain(0.5f)==1,
            "SFX: quiet segment seek boundaries are faded while the middle remains audible");
    }
    private static void Registry(Action<bool,string> check)
    {
        using(var log=new ManualLogSource("SfxChecks"))
        using(var registry=new SorceryAudioRegistry(log))
        {
            registry.Register(SorceryAudioIds.Impulse); registry.Register(SorceryAudioIds.TelekinesisLoop);
            registry.RegisterAlias(SorceryAudioIds.TelekinesisThrow,SorceryAudioIds.Impulse);
            registry.RegisterAlias(SorceryAudioIds.QuickThrowLaunch,SorceryAudioIds.Impulse);
            registry.RegisterAlias(SorceryAudioIds.QuickThrowPrepare,SorceryAudioIds.TelekinesisLoop);
            check(registry.ClipId(AbilitySfxState.Sound(AbilityEffectKind.Thrown))==SorceryAudioIds.Impulse
                &&registry.ClipId(AbilitySfxState.Sound(AbilityEffectKind.QuickThrown))==SorceryAudioIds.Impulse
                &&registry.ClipId(AbilitySfxState.Sound(AbilityEffectKind.ImpulseCommitted))==SorceryAudioIds.Impulse,
                "SFX: distinct action Audio IDs resolve to one registered Impulse clip");
            check(registry.ClipId(AbilitySfxState.Sound(AbilityEffectKind.QuickPreparing))==SorceryAudioIds.TelekinesisLoop,
                "SFX: prepare and hold reuse one registered hum clip");
            check(registry.Resolve(SorceryAudioIds.TelekinesisThrow)==null&&registry.Resolve(null)==null,
                "SFX: missing asset/alias is cached and remains cosmetic");
            registry.Register("test_missing_wav","ReddeqsUtilitySorcery.Assets.missing.wav");
            registry.Register("test_corrupt_wav",SorceryAssets.Textures.TelekinesisRune);
            check(registry.Resolve("test_missing_wav")==null&&registry.Resolve("test_corrupt_wav")==null,
                "SFX: actual registry isolates absent WAV and corrupt/non-WAV payload before native audio allocation");
            var duplicateRejected=false;
            try { registry.Register("test_missing_wav"); } catch(InvalidOperationException) { duplicateRejected=true; }
            check(duplicateRejected,"SFX: failed asset is registered once rather than retried per callback");
        }
        var file=new ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+".cfg"),false) { SaveOnConfigSet=false };
        var config=new SorceryEffectConfig(file);
        ConfigBindings.EffectsVolume(file).Value=0.5f;
        check(Math.Abs(config.Volume.Value-0.35f)<0.001f,"SFX: global volume scales authored mix once");
        ConfigBindings.EffectsVolume(file).Value=0;
        check(config.Volume.Value*config.HoldVolume.Value==0&&config.Volume.Value*config.ImpulseVolume.Value==0
            &&config.Volume.Value*config.RecallVolume.Value==0&&config.Volume.Value*config.RecallCatchVolume.Value==0,
            "SFX: EffectsVolume zero mutes every supplied ability sound");
    }
    private static void Isolation(Action<bool,string> check)
    {
        var received=0;var id=Guid.NewGuid();
        Action<AbilityEffectEvent> broken=_=>throw new InvalidOperationException("audio unavailable");
        Action<AbilityEffectEvent> observer=e=>{if(e.Kind==AbilityEffectKind.RecallCaught&&e.OperationId==id)received++;};
        AbilityEffectEvents.Raised+=broken;AbilityEffectEvents.Raised+=observer;
        try { AbilityEffectEvents.Emit(AbilityEffectKind.RecallCaught,null,AbilityIds.Telekinesis,operationId:id); }
        finally { AbilityEffectEvents.Raised-=broken;AbilityEffectEvents.Raised-=observer; }
        check(received==1,"SFX: failing presentation subscriber cannot cancel gameplay or block another subscriber");
        AbilityEffectEvents.Emit(AbilityEffectKind.RecallCaught,null,AbilityIds.Telekinesis,operationId:id);
        check(received==1,"SFX: unsubscribe/shutdown leaves no cosmetic event listener active");
    }
}
