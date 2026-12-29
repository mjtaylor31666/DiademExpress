using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace DiademExpress;

internal static unsafe class GameUi
{
    internal static AtkUnitBase* Find(string name) => Plugin.Gui.GetAddonByName<AtkUnitBase>(name,1);
    internal static bool IsOpen(string name) { var a=Find(name);return a!=null && a->IsVisible; }
    internal static bool AnyDialogue => IsOpen("SelectString") || IsOpen("SelectIconString") || IsOpen("SelectYesno") ||
        IsOpen("Talk") || IsOpen("ContentsFinderConfirm");
    internal static string Read(AtkTextNode* node) => node == null ? "" : node->NodeText.ToString();
    internal static bool ChooseMenu(bool diadem, out string detail)
    {
        detail = "";
        if (IsOpen("SelectString"))
        {
            var a=Plugin.Gui.GetAddonByName<AddonSelectString>("SelectString",1);
            if (a==null || !a->IsReady) return false;
            return Choose(&a->AtkUnitBase,&a->PopupMenu.PopupMenu,diadem,out detail);
        }
        if (IsOpen("SelectIconString"))
        {
            var a=Plugin.Gui.GetAddonByName<AddonSelectIconString>("SelectIconString",1);
            if (a==null || !a->IsReady) return false;
            return Choose(&a->AtkUnitBase,&a->PopupMenu.PopupMenu,diadem,out detail);
        }
        return false;
    }
    private static bool Choose(AtkUnitBase* addon, PopupMenu* menu, bool diadem, out string detail)
    {
        detail="";
        if (menu==null || menu->EntryNames==null || menu->EntryCount<=0 || menu->EntryCount>32) return false;
        var index=-1;
        for (var i=0;i<menu->EntryCount;i++)
        {
            var label=menu->EntryNames[i].ToString();
            if (!TravelRules.IsTravelChoice(label,diadem)) continue;
            if (index!=-1) { detail="More than one travel option matches; select the desired one manually."; return false; }
            index=i; detail=label;
        }
        if (index<0) { detail="No recognized travel choice; check that the destination is unlocked.";return false; }
        addon->FireCallbackInt(index);
        return true;
    }

    // Replay a real registered button-click event rather than guessing UI callback indices.
    internal static bool ClickButton(AtkUnitBase* owner, AtkComponentButton* button)
    {
        if (owner==null || button==null || !owner->IsReady || !owner->IsVisible || !button->IsEnabled || button->OwnerNode==null) return false;
        var evt=button->OwnerNode->AtkResNode.AtkEventManager.Event;
        for(var i=0;evt!=null && i<48;i++,evt=evt->NextEvent)
        {
            if(evt->State.EventType!=AtkEventType.ButtonClick || evt->Listener!=(AtkEventListener*)owner) continue;
            var local=*evt;
            local.NextEvent=null;
            owner->ReceiveEvent(AtkEventType.ButtonClick,(int)local.Param,&local);
            return true;
        }
        return false;
    }
    internal static bool Yes()
    {
        var a=Plugin.Gui.GetAddonByName<AddonSelectYesno>("SelectYesno",1);
        if(a==null || !a->IsReady || !a->IsVisible || a->YesButton==null || !a->YesButton->IsEnabled) return false;
        if(ClickButton(&a->AtkUnitBase,a->YesButton)) return true;
        return a->FireCallbackInt(0);
    }
    internal static string YesPrompt()
    {
        var a=Plugin.Gui.GetAddonByName<AddonSelectYesno>("SelectYesno",1);
        return a!=null && a->IsVisible && a->IsReady ? Read(a->PromptText):"";
    }
    internal static bool AdvanceTalk()
    {
        var a=Plugin.Gui.GetAddonByName<AddonTalk>("Talk",1);
        var stage=AtkStage.Instance();
        if(a==null || stage==null || !a->IsReady || !a->IsVisible) return false;
        // The dialogue is a clickable subtitle panel; synthesize ordinary mouse events.
        foreach(var type in new[]{AtkEventType.MouseDown,AtkEventType.MouseClick,AtkEventType.MouseUp})
        {
            var ev=new AtkEvent { Listener=(AtkEventListener*)a,Target=&stage->AtkEventTarget,
                State=new AtkEventState { EventType=type,StateFlags=AtkEventStateFlags.Pooled|AtkEventStateFlags.Unk3 } };
            var input=new AtkEventData();
            a->ReceiveEvent(type,0,&ev,&input);
        }
        return true;
    }
    internal static bool Commence(out string detail)
    {
        detail="";
        var a=Plugin.Gui.GetAddonByName<AddonContentsFinderConfirm>("ContentsFinderConfirm",1);
        if(a==null || !a->IsReady || !a->IsVisible) return false;
        var title=Read(a->AtkTextNode230);
        if(!TravelRules.IsDiademTitle(title)) { detail="Unexpected duty confirmation: "+title;return false; }
        if(ClickButton(&a->AtkUnitBase,a->CommenceButton)) return true;
        detail="Diadem duty is ready; click Commence if the button cannot be activated.";
        return false;
    }
}
