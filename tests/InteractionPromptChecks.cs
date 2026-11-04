using System;
using ReddeqsUtilitySorcery.Dreams;

internal static class InteractionPromptChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const string use="[<color=yellow><b>E</b></color>] ",resume="Продолжить сновидение";
        var bed="Reddeq's кровать\n";
        foreach(var action in new[]{"Спать","Установить точку возрождения","Занять кровать"})
            check(DreamInteractionPrompt.ReplaceBedUseAction(bed+use+action,use,resume)==bed+use+resume,
                "Bed replaces its existing use action without adding a second prompt: "+action);
        var duplicate=bed+use+"Спать\n"+use+resume;
        var fixedHint=DreamInteractionPrompt.ReplaceBedUseAction(duplicate,use,resume);
        check(fixedHint==bed+use+resume,"Existing duplicate use hints collapse to one action while retaining bed identity");
        check(DreamInteractionPrompt.ReplaceBedUseAction(fixedHint,use,resume)==fixedHint,
            "Applying the bed hint twice remains idempotent");
        var secondary="\n[Shift + E] Other action\nWard information";
        check(DreamInteractionPrompt.ReplaceBedUseAction(bed+use+"Спать"+secondary,use,resume)==bed+use+resume+secondary,
            "Replacing primary use preserves secondary controls and unrelated information");
        foreach(var binding in new[]{"F","<sprite name=button_a>"})
        {
            var prefix=use.Replace("E",binding);
            check(DreamInteractionPrompt.ReplaceBedUseAction(bed+prefix+"Sleep",prefix,"Resume dream")==bed+prefix+"Resume dream",
                "Bed rewriting accepts native remapped or gamepad binding: "+binding);
        }
        check(DreamInteractionPrompt.ReplaceBedUseAction("Another player's bed",use,resume)=="Another player's bed\n"+use+resume,
            "A bed with no native use line gets exactly one dream action");
        check(DreamInteractionPrompt.ReplaceBedUseAction(null,use,resume)==use+resume,
            "Empty hover text produces a single action without a blank title");
    }
}