using System.Windows;
using System.Windows.Controls;
namespace TkaScribe;

// Trash button in the model menus: visible only for installed models, disabled for the model in use, confirmed, shared files kept.
internal static class ModelTrashTests
{
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Install(string id){foreach(var file in ModelStore.Get(id).Files){using var stream=new FileStream(ModelStore.PathOf(file),FileMode.Create);stream.SetLength(file.Bytes);}}
    internal static void Check(){
        string folder=Path.Combine(Path.GetTempPath(),"tka-trash-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string? previous=Environment.GetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT");var confirm=ModelTrash.Confirm;
        try{
            Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",folder);Install("nemotron");Install("whisper-base");Install("parakeet-ultra");var messages=new List<string>();
            var picker=new RecognitionPicker(()=>new ModelOptions{SelectedModel="nemotron"},_=>true,report:messages.Add);
            var inUse=picker.TrashOf("nemotron");var other=picker.TrashOf("whisper-base");var absent=picker.TrashOf("parakeet");
            Require(inUse.Visibility==Visibility.Visible&&!inUse.IsEnabled&&((string)inUse.ToolTip).StartsWith("In use"),"The model in use shows a disabled trash button with the reason");
            Require(other.Visibility==Visibility.Visible&&other.IsEnabled&&absent.Visibility==Visibility.Collapsed,"An installed model has an active trash button; a missing model has none");
            Require(!string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(other)),"The trash button has an accessible name");
            // The default recognition model is part of the app: installed, but no trash button next to it.
            Require(ModelStore.Installed("parakeet-ultra")&&picker.TrashOf("parakeet-ultra").Visibility==Visibility.Visible&&!picker.TrashOf("parakeet-ultra").IsEnabled&&((string)picker.TrashOf("parakeet-ultra").ToolTip).Contains("cannot be deleted"),"The default recognition model shows a lighter, disabled trash can that explains why"); ModelTrash.Confirm=_=>true;picker.TrashOf("parakeet-ultra").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Require(ModelStore.Installed("parakeet-ultra"),"The default recognition model is never deleted");
            // While another action runs (recording, summary, ...) every can is dimmed, disabled, explains why, and a forced click only reports it.
            picker.SetLocked(true);Require(!other.IsEnabled&&other.Opacity<1&&((string)other.ToolTip).Contains("running")&&System.Windows.Controls.ToolTipService.GetShowOnDisabled(other),"While an action runs the trash can is dimmed and explains why");
            ModelTrash.Confirm=_=>true;int before=messages.Count;other.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Require(ModelStore.Installed("whisper-base")&&messages.Count>before&&messages[^1].Contains("cannot be deleted now"),"A click on a blocked can keeps the model and says why");
            picker.SetLocked(false);Require(other.IsEnabled&&other.Opacity==1,"The can is active again once the action is finished");
            // Installed models come first, then one separator, then the models that are not downloaded.
            var order=picker.VisualOrder.ToArray();int line=Array.IndexOf(order,"|");
            Require(line>0&&order.Take(line).All(ModelStore.Installed)&&order.Skip(line+1).All(id=>!ModelStore.Installed(id))&&order.Count(x=>x=="|")==1&&order.Take(line).Contains("nemotron")&&order.Skip(line+1).Contains("parakeet"),"Recognition menu: downloaded models first, a separator, then the others"+string.Join(",",order));
            string baseFile=Path.Combine(folder,"ggml-base-q5_1.bin"),vad=Path.Combine(folder,"ggml-silero-v6.2.0.bin");string? asked=null;
            ModelTrash.Confirm=text=>{asked=text;return false;};other.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(asked!=null&&asked.Contains("Whisper Base")&&asked.Contains("MB")&&File.Exists(baseFile),"Declining the confirmation keeps the model; the question names model and size");
            ModelTrash.Confirm=_=>true;inUse.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Require(File.Exists(Path.Combine(folder,"nemotron-3.5-asr-streaming-0.6b.q8_0.gguf")),"The model in use is never deleted, even by a forced click");
            other.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!File.Exists(baseFile)&&!File.Exists(vad)&&other.Visibility==Visibility.Collapsed&&messages.Any(m=>m.Contains("deleted")),"Confirming deletes the model with its unshared files, hides the button and reports it");
            // A file shared with another installed model stays.
            Install("whisper");Install("whisper-base");var again=new RecognitionPicker(()=>new ModelOptions{SelectedModel="nemotron"},_=>true,report:messages.Add);again.TrashOf("whisper-base").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!File.Exists(baseFile)&&File.Exists(vad),"The speech detector shared with Whisper Medium stays when Whisper Base is deleted");
            // Summary menu: the model chosen for summaries is protected, another installed level can be removed.
            Install("qwen3.5-2b-q4");Install("qwen3.5-9b-q4");string small=ModelStore.Get("qwen3.5-2b-q4").Files[0].Name;string chosen=small;int changes=0;
            var summary=new SummaryModelPicker(()=>chosen,_=>true,report:messages.Add);summary.AvailabilityChanged+=()=>changes++;summary.Refresh();
            Require(summary.HasModel&&summary.TrashOf("qwen3.5-2b-q4").IsEnabled&&summary.TrashOf("qwen3.5-9b-q4").IsEnabled&&summary.TrashOf("qwen3.5-2b-q4").Visibility==Visibility.Visible,"The chosen (default) summary model can be deleted, like any other");
            var summaryOrder=summary.VisualOrder.ToArray();Require(summaryOrder.SequenceEqual(new[]{"qwen3.5-2b-q4","qwen3.5-9b-q4","|","qwen3.5-4b-q4","qwen3.6-35b-a3b-iq4xs","bonsai-2.5-27b-q2"}),"Summary menu: the model in use, the other downloaded ones, a separator, then the others: "+string.Join(",",summaryOrder));
            summary.TrashOf("qwen3.5-2b-q4").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(!ModelStore.Installed("qwen3.5-2b-q4")&&!summary.HasModel&&summary.OpenButton.Content is DockPanel title&&title.Children.OfType<TextBlock>().Any(t=>t.Text=="· not installed")&&changes>0,"0.12: deleting the chosen summary model leaves no usable model; the chip says the chosen one is not installed");
            Require(summary.VisualOrder.ToArray().SequenceEqual(new[]{"qwen3.5-9b-q4","|","qwen3.5-2b-q4","qwen3.5-4b-q4","qwen3.6-35b-a3b-iq4xs","bonsai-2.5-27b-q2"}),"The deleted model moves below the separator");
            var pane=new SummaryPane(new SummaryOptions{Model=small},16);pane.Tick(false,false,false,TimeSpan.Zero);
            Require(!pane.ModelAvailable&&pane.ModelWarning.Visibility==Visibility.Visible&&!pane.RebuildButton.IsEnabled,"Without a model the pane warns and Rebuild all is disabled");
            Install("qwen3.5-2b-q4");pane.ModelPicker.Refresh();pane.Tick(false,false,false,TimeSpan.Zero);
            Require(pane.ModelAvailable&&pane.ModelWarning.Visibility==Visibility.Collapsed&&pane.RebuildButton.IsEnabled,"Installing the model again removes the warning");
            pane.Tick(true,true,false,TimeSpan.Zero);Require(pane.Working&&!pane.RebuildButton.IsEnabled,"The summary spinner turns while a summary is processed");pane.Tick(true,false,false,TimeSpan.Zero);Require(!pane.Working,"The summary spinner stops when processing ends");
        }finally{ModelTrash.Confirm=confirm;Environment.SetEnvironmentVariable("LIVE_TRANSCRIPT_MODELS_ROOT",previous);try{Directory.Delete(folder,true);}catch{}}
        Console.WriteLine("PASS: trash buttons in both model menus (confirmation, model in use protected, shared files kept)");
    }
}