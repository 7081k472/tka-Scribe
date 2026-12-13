using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
namespace TkaScribe;
// Trash button for a downloaded model, shown in the recognition and summary model menus. The model in use cannot be deleted;
// a confirmation names the size, files shared with another installed model stay (ModelStore.Delete), and the model can be
// downloaded again from the same menu.
internal sealed class ModelTrash
{
    // Replaced in tests; the default asks with a standard confirmation.
    internal static Func<string,bool> Confirm=text=>MessageBox.Show(text,"Delete model",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    readonly string id;readonly Func<string?> blocker;readonly Action<string> status;readonly Action changed;readonly bool permanent;
    internal Button Button {get;}
    // permanent = the model is part of the application and is never offered for deletion (no trash button at all).
    // blocker returns the reason why the model cannot be deleted right now (null = free); it is shown in the tooltip and the can is dimmed.
    internal ModelTrash(string id,Func<string?> blocker,Action<string> status,Action changed,bool permanent=false){
        this.id=id;this.permanent=permanent;this.blocker=blocker;this.status=status;this.changed=changed;var package=ModelStore.Get(id);
        Button=new Button{Name="Trash_"+id.Replace('-','_').Replace('.','_'),Content=Iconography.Create("\uE74D"),Width=28,Height=28,MinHeight=0,Padding=new Thickness(5),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        Button.SetResourceReference(FrameworkElement.StyleProperty,"IconButton");ToolTipService.SetShowOnDisabled(Button,true);
        AutomationProperties.SetName(Button,permanent?package.Title+" is the default model and cannot be deleted":"Delete "+package.Title+" from this PC");Button.Click+=(_,_)=>Delete();Update();
    }
    // Shown for an installed model; disabled while the model is in use. A permanent model shows the crossed-out can with the reason.
    internal void Update(){
        var package=ModelStore.Get(id);bool installed=ModelStore.Installed(id);string? reason=blocker();bool loading=ModelStore.Downloading(id);
        Button.Visibility=installed?Visibility.Visible:Visibility.Collapsed;Button.IsEnabled=!permanent&&reason==null&&!loading;
        // A can that cannot be used right now is dimmed and says why (another action is running, the model is in use, a download is open).
        Button.Opacity=Button.IsEnabled?1:.4;
        Button.ToolTip=permanent?"Default model · cannot be deleted":reason!=null?reason:loading?"Not available while this model is downloading: pause the download first":"Delete "+package.Title+" ("+package.Size+") from the models folder";
        AutomationProperties.SetHelpText(Button,Button.IsEnabled?"":(string)Button.ToolTip);
    }
    internal bool Delete(){
        var package=ModelStore.Get(id);if(permanent||!ModelStore.Installed(id))return false;
        if(blocker() is {} reason){status(package.Title+" cannot be deleted now · "+reason);Update();return false;}
        if(!Confirm("Delete "+package.Title+" ("+package.Size+") from the models folder?\n\nFiles shared with another installed model stay. You can download it again later."))return false;
        try{ModelStore.Delete(id);status(package.Title+" deleted · download it again from this menu if needed");}
        catch(Exception ex){status("Could not delete "+package.Title+": "+ex.Message);}
        Update();changed();return !ModelStore.Installed(id);
    }
}