using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace TkaScribe;

// 0.14.0.0 / 0.14.0.3 (user requests 2026-12-09): "Additional information" for a recording. Text and screenshots pasted into the card below
// the transcript (extended view) become part of the transcript at the time they were added: in the window as a grey box, in the saved
// text file and in copies as a block between two lines. Pasted text as it is, screenshots as the text recognized in them (local OCR, the
// engine of the screen text), always at once; the images are kept in the sub-folder "Add. Info" of the meeting folder.
internal sealed class AddInfoItem
{
    internal int Number;internal DateTimeOffset Added=DateTimeOffset.Now;
    internal string? Text;                 // pasted or typed text
    internal byte[]? Png;                  // pasted image (PNG)
    internal string? Recognized;           // text read from the image
    internal string State="text";          // text · waiting · reading · done · empty · failed
    internal string? SavedPath;            // where the image was saved (Add. Info)
    // 0.15.1.4 (user request 2026-12-14): text read from a recorded display (Screens with screen text) is part of the transcript too.
    internal int Screen;                   // display number for screen text, 0 for additional information
    internal string? ScreenImage;          // the screen image the text was read from
    internal bool IsImage=>Png!=null;
    internal bool IsScreen=>Screen>0;
    internal string ImageName=>$"info-{Number:00}_{Added.ToLocalTime():HH-mm-ss}.png";
}

internal sealed class AdditionalInfo
{
    internal const string Folder="Add. Info";
    internal const string Title="ADDITIONAL INFORMATION";
    internal const string ScreenTitle="SCREEN TEXT";
    // Screen text shorter than this (a clock, a single word that changed) is not put into the transcript; it stays in the screen text file.
    internal const int ScreenMinimum=12;
    internal static AddInfoItem FromScreen(ScreenText text)=>new(){Screen=text.Display,Added=text.Time,Text=text.Text,ScreenImage=text.Image};
    internal const string Separator="--------------------------------------------------------------------------------";
    readonly List<AddInfoItem> items=new();readonly object gate=new();int next=1;
    internal event Action? Changed;
    internal IReadOnlyList<AddInfoItem> Items{get{lock(gate)return items.ToArray();}}
    internal int Count{get{lock(gate)return items.Count;}}
    internal bool HasContent=>Count>0;
    internal bool Pending{get{lock(gate)return items.Any(i=>i.State is "waiting" or "reading");}}
    // Tests replace the OCR (no models needed).
    internal static Func<byte[],string>? ReadForTest;
    internal AddInfoItem AddText(string text){
        text=text.Replace("\r\n","\n").Trim();if(text.Length==0)throw new ArgumentException("Empty text");
        AddInfoItem item;lock(gate){item=new AddInfoItem{Number=next++,Text=text};items.Add(item);}Changed?.Invoke();return item;
    }
    internal AddInfoItem AddImage(BitmapSource image){
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var memory=new MemoryStream();encoder.Save(memory);
        return AddPng(memory.ToArray());
    }
    internal AddInfoItem AddPng(byte[] png){AddInfoItem item;lock(gate){item=new AddInfoItem{Number=next++,Png=png,State="waiting"};items.Add(item);}Changed?.Invoke();return item;}
    internal void Remove(AddInfoItem item){bool removed;lock(gate)removed=items.Remove(item);if(removed)Changed?.Invoke();}
    internal int IndexOf(AddInfoItem item){lock(gate)return items.IndexOf(item);}
    internal void Restore(AddInfoItem item,int index){lock(gate){if(items.Contains(item))return;items.Insert(Math.Clamp(index,0,items.Count),item);}Changed?.Invoke();}
    internal void Clear(){lock(gate){items.Clear();next=1;}Changed?.Invoke();}
    // Reads the text of every image that has not been read yet (one after the other, off the UI thread).
    internal async Task ReadAll(CancellationToken token=default){
        AddInfoItem[] waiting;lock(gate)waiting=items.Where(i=>i.State=="waiting").ToArray();if(waiting.Length==0)return;
        foreach(var item in waiting)item.State="reading";Changed?.Invoke();
        await Task.Run(()=>{
            OcrEngine? engine=null;
            try{
                foreach(var item in waiting){
                    if(token.IsCancellationRequested){item.State="waiting";continue;}
                    try{
                        string text;
                        if(ReadForTest!=null)text=ReadForTest(item.Png!);
                        else{
                            if(!OcrEngine.Available)throw new FileNotFoundException("The text recognition files (Program\\Ocr) are missing.");
                            engine??=new OcrEngine(Math.Max(1,Environment.ProcessorCount/2));
                            using var bitmap=new System.Drawing.Bitmap(new MemoryStream(item.Png!));text=string.Join("\n",OcrEngine.Lines(engine.Recognize(bitmap)));
                        }
                        item.Recognized=text.Trim();item.State=item.Recognized.Length>0?"done":"empty";
                    }catch(Exception ex){item.Recognized="(text recognition failed: "+ex.Message+")";item.State="failed";}
                    Changed?.Invoke();
                }
            }finally{engine?.Dispose();}
        },CancellationToken.None);
        Changed?.Invoke();
    }
    // Saves the images that are not saved yet into "<meeting folder>\Add. Info".
    internal void SaveImages(string meetingFolder){
        if(string.IsNullOrEmpty(meetingFolder))return;AddInfoItem[] images;lock(gate)images=items.Where(i=>i.IsImage&&i.SavedPath==null).ToArray();if(images.Length==0)return;
        string folder=Path.Combine(meetingFolder,Folder);Directory.CreateDirectory(folder);
        foreach(var item in images){string path=Path.Combine(folder,item.ImageName);File.WriteAllBytes(path,item.Png!);item.SavedPath=path;}
        Changed?.Invoke();
    }
    // The text of an entry as shown and saved: pasted text, recognized text, or what became of the recognition.
    internal static string TextOf(AddInfoItem item)=>!item.IsImage?item.Text!:item.State switch{"done"=>item.Recognized!,"empty"=>"(no text recognized in this image)","failed"=>item.Recognized??"(text recognition failed)",_=>"(text is being recognized)"};
    // 0.15.1.4 (user request 2026-12-14): every block says that it was not spoken and where it comes from, so a later reading of the
    // transcript (by a person or a language model) does not take it for speech.
    internal static string Note(AddInfoItem item)=>item.IsScreen?$"(Not spoken: text read automatically from screen {item.Screen} of the screen recording at this time; only the lines that were new on that screen.)"
        :item.IsImage?"(Not spoken: text recognized in a screenshot that was added as additional material at this time.)"
        :"(Not spoken: text that was added as additional material at this time.)";
    // The block of an entry in the saved transcript and in copies, between two lines.
    internal static string Entry(AddInfoItem item){
        string nl=Environment.NewLine,kind=item.IsScreen?$"SCREEN {item.Screen} (OCR)"+(item.ScreenImage is {Length:>0} image?" · "+Path.GetFileName(image):""):item.IsImage?$"SCREENSHOT {item.Number} (OCR) · {Folder}\\{item.ImageName}":$"TEXT {item.Number}";
        return Separator+nl+$"[{item.Added.ToLocalTime():HH:mm:ss}] {(item.IsScreen?ScreenTitle:Title)} · {kind}"+nl+Note(item)+nl+TextOf(item).Replace("\r\n","\n").Replace("\n",nl)+nl+Separator;
    }
}

// The card below the transcript (extended view). Text and screenshots are pasted with Ctrl+V or typed and added
// with Enter; every entry can be removed with ✕; the head can fold the card to its title line.
internal sealed class AdditionalInfoPane : Border
{
    readonly AdditionalInfo store;readonly StackPanel list=new(){Name="AddInfoList"};readonly ScrollViewer scroller;readonly TextBox input=new(){Name="AddInfoInput",FontSize=14,AcceptsReturn=false,TextWrapping=TextWrapping.Wrap,Height=NormalField,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6,3,6,3)};
    readonly TextBlock count=new(){FontSize=12,VerticalAlignment=VerticalAlignment.Center},hint=new(){Name="AddInfoHint",FontSize=12,TextWrapping=TextWrapping.Wrap,MaxWidth=560,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
    readonly FrameworkElement body;readonly System.Windows.Shapes.Path chevron;readonly Button head;
    // 0.14.0.1 (user request 2026-12-09, design variant B): an own card docked below the transcript over its full width instead of a card
    // floating over it. Unfolded: the note field on the left, the entries as tiles side by side on the right (scrolling sideways); folded:
    // the title line only.
    internal bool Folded {get;private set;}
    // The side padding follows the transcript card (16, compact 8), so both titles start in line.
    double side=16;internal double Side{get=>side;set{side=value;Pad();}}
    // 0.14.0.1 (user request 2026-12-09): a fixed height that does not follow the window: the note field is 60 high (compact 48) and the
    // entry strip exactly as high, its sideways scroll bar ending in line with the bottom of the note field.
    internal const double NormalField=60,CompactField=48;
    internal double FieldHeight{get=>input.Height;set{input.Height=value;scroller.Height=value;}}
    void Pad()=>Padding=new Thickness(side,Folded||Tight?6:8,side,Folded||Tight?6:10);
    internal TextBox Input=>input;internal int Entries=>list.Children.Count;internal string Hint=>hint.Text;internal TextBlock HintBlock=>hint;
    internal Func<string>? HintText;
    internal AdditionalInfoPane(AdditionalInfo store){
        this.store=store;Name="AdditionalInfo";CornerRadius=new CornerRadius(6);BorderThickness=new Thickness(1);Padding=new Thickness(12,8,12,10);
        AppTheme.Bind(this,BackgroundProperty,"Card");AppTheme.Bind(this,BorderBrushProperty,"Line");AutomationProperties.SetName(this,"Additional information");
        var dock=new DockPanel();Child=dock;
        var head=new Button{Name="AddInfoFold",Padding=new Thickness(0),Focusable=true,HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Cursor=Cursors.Hand,ToolTip="Fold or unfold the additional information"};
        head.Template=Plain();var headRow=new DockPanel{Margin=new Thickness(0,0,0,4)};chevron=ModelCards.Chevron(new Thickness(6,0,0,0));DockPanel.SetDock(chevron,Dock.Right);headRow.Children.Add(chevron);
        AppTheme.Bind(count,TextBlock.ForegroundProperty,"Muted");DockPanel.SetDock(count,Dock.Right);headRow.Children.Add(count);
        headRow.Children.Add(AppTheme.Section(new TextBlock{Text="Additional information",VerticalAlignment=VerticalAlignment.Center}));head.Content=headRow;head.Click+=(_,_)=>Fold(!Folded);
        DockPanel.SetDock(head,Dock.Top);dock.Children.Add(head);
        // Left: the note field (several lines high, the one exception to the 30 px field height); right: the hint or the entries as tiles.
        var left=new StackPanel{Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Top};
        var placeholder=new TextBlock{Text="Type or paste text or a screenshot (Ctrl⁠+⁠V)",FontSize=14,IsHitTestVisible=false,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(9,4,6,0)};AppTheme.Bind(placeholder,TextBlock.ForegroundProperty,"Muted");
        var inputHost=new Grid();inputHost.Children.Add(input);inputHost.Children.Add(placeholder);input.TextChanged+=(_,_)=>placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        AutomationProperties.SetName(input,"Add text or paste a screenshot (Ctrl+V); Enter adds it");left.Children.Add(inputHost);
        AppTheme.Bind(hint,TextBlock.ForegroundProperty,"Muted");
        list.Orientation=Orientation.Horizontal;
        scroller=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false,Height=NormalField,VerticalAlignment=VerticalAlignment.Top};
        var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=new GridLength(260)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        grid.Children.Add(left);Grid.SetColumn(scroller,1);grid.Children.Add(scroller);
        // 0.14.0.3 (user request 2026-12-09): the explanation stands right of the note field and gives way to the first entry.
        Grid.SetColumn(hint,1);grid.Children.Add(hint);body=grid;dock.Children.Add(grid);
        this.head=head;
        // Enter adds the typed text; Ctrl+V with an image adds the image, with text it adds the text at once when the box is empty.
        input.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;AddTyped();}};
        // 0.14.0.1 (defect 2026-12-09: screenshots could not be pasted): a TextBox reports Paste as not executable when the clipboard
        // holds only an image, so Ctrl+V never reached the handler. Ctrl+V / Shift+Insert are now taken in PreviewKeyDown of the whole card,
        // and Paste stays executable for images and image files.
        PreviewKeyDown+=(_,e)=>{if(IsPasteKey(e)&&(HasImage()||!input.IsKeyboardFocused||input.Text.Trim().Length==0)&&Paste())e.Handled=true;};
        CommandManager.AddPreviewCanExecuteHandler(input,(_,e)=>{if(e.Command==ApplicationCommands.Paste&&HasImage()){e.CanExecute=true;e.Handled=true;}});
        CommandManager.AddPreviewExecutedHandler(input,(_,e)=>{if(e.Command==ApplicationCommands.Paste&&(HasImage()||input.Text.Trim().Length==0)&&Paste())e.Handled=true;});
        // Image files can also be dropped on the card.
        AllowDrop=true;DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] dropped){foreach(var f in dropped.Where(IsImageFile))try{store.AddPng(ToPng(f));}catch(Exception ex){Problem("Could not add "+Path.GetFileName(f)+": "+ex.Message);}e.Handled=true;}};
        store.Changed+=()=>Dispatcher.BeginInvoke(new Action(Refresh));Refresh();
    }
    static ControlTemplate Plain(){var t=new ControlTemplate(typeof(Button));var p=new FrameworkElementFactory(typeof(ContentPresenter));var b=new FrameworkElementFactory(typeof(Border));b.SetValue(Border.BackgroundProperty,Brushes.Transparent);b.AppendChild(p);t.VisualTree=b;return t;}
    // In a very low window the card shows only its title line (Tight), without changing the user's fold state.
    internal bool Tight{get;private set;}
    internal void Squeeze(bool tight){if(tight==Tight)return;Tight=tight;Fold(Folded);}
    internal void Fold(bool folded){Folded=folded;bool shut=folded||Tight;body.Visibility=shut?Visibility.Collapsed:Visibility.Visible;if(head.Content is DockPanel hr)hr.Margin=new Thickness(0,0,0,shut?0:4);Pad();chevron.RenderTransform=new RotateTransform(folded?180:0);FoldChanged?.Invoke();}
    internal event Action? FoldChanged;
    void Problem(string text){if(store.Count==0)hint.Text=text;else count.Text=text;}
    internal void AddTyped(){string text=input.Text.Trim();if(text.Length==0)return;store.AddText(text);input.Text="";}
    // Pastes from the clipboard: an image becomes an image entry; text goes in as an entry when the box is empty (otherwise into the box).
    static bool IsPasteKey(KeyEventArgs e)=>e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control||e.Key==Key.Insert&&Keyboard.Modifiers==ModifierKeys.Shift;
    static bool IsImageFile(string f)=>new[]{".png",".jpg",".jpeg",".bmp",".gif"}.Contains(Path.GetExtension(f).ToLowerInvariant());
    internal static bool HasImage(){try{return AppClipboard.ContainsImage()||AppClipboard.ContainsData("PNG")||AppClipboard.ContainsFileDropList()&&AppClipboard.GetFileDropList().Cast<string>().Any(IsImageFile);}catch(Exception){return false;}}
    // The image on the clipboard as PNG bytes: the "PNG" format first (Snipping Tool, browsers; keeps the exact pixels), otherwise the
    // bitmap, converted to opaque Bgr32 (a device-independent bitmap often carries an empty alpha channel and would save as transparent).
    internal static byte[]? ClipboardPng(){
        if(AppClipboard.ContainsData("PNG")&&AppClipboard.GetData("PNG") is MemoryStream png){try{var frame=BitmapDecoder.Create(png,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];return Encode(frame);}catch(Exception fault){Faults.Note("pasted image",fault);}}
        if(AppClipboard.ContainsImage()&&AppClipboard.GetImage() is BitmapSource image)return Encode(new FormatConvertedBitmap(image,PixelFormats.Bgr32,null,0));
        return null;
    }
    static byte[] Encode(BitmapSource source){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(source));using var memory=new MemoryStream();encoder.Save(memory);return memory.ToArray();}
    internal bool Paste(){
        try{
            if(ClipboardPng() is {} bytes){store.AddPng(bytes);return true;}
            if(AppClipboard.ContainsFileDropList()){var files=AppClipboard.GetFileDropList().Cast<string>().Where(IsImageFile).ToArray();if(files.Length>0){foreach(var f in files)store.AddPng(ToPng(f));return true;}}
            if(AppClipboard.ContainsText()&&input.Text.Trim().Length==0){string text=AppClipboard.GetText();if(text.Trim().Length>0){store.AddText(text);return true;}}
        }catch(Exception ex){Problem("Paste failed: "+ex.Message);return true;}
        return false;
    }
    static byte[] ToPng(string file){var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.UriSource=new Uri(file);image.EndInit();var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var memory=new MemoryStream();encoder.Save(memory);return memory.ToArray();}
    // An entry was removed with ✕ (the main window offers to undo it).
    internal event Action<AddInfoItem,int>? Removed;
    internal void Refresh(){
        var items=store.Items;list.Children.Clear();
        foreach(var item in items)list.Children.Add(Entry(item));
        count.Text=items.Count==0?"":items.Count==1?"1 item":items.Count+" items";
        hint.Text=HintText?.Invoke()??"";hint.Visibility=items.Count==0?Visibility.Visible:Visibility.Collapsed;
        scroller.Visibility=items.Count==0?Visibility.Collapsed:Visibility.Visible;scroller.ScrollToEnd();
    }
    FrameworkElement Entry(AddInfoItem item){
        var row=new DockPanel();var b=new Border{CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(1),Padding=new Thickness(6,4,4,4),Margin=new Thickness(0,0,0,4),Child=row,Tag=item};
        // One line per tile (name · state, or the text), as high as the strip; the full text is in the tooltip.
        b.MaxWidth=340;b.Margin=new Thickness(0,0,6,0);b.VerticalAlignment=VerticalAlignment.Stretch;b.Padding=new Thickness(4,2,2,2);
        AppTheme.Bind(b,Border.BackgroundProperty,"Bg");AppTheme.Bind(b,Border.BorderBrushProperty,"Line");
        var remove=MainWindow.IconButton("","Remove this entry");remove.Name="AddInfoRemove";remove.Width=remove.Height=24;remove.VerticalAlignment=VerticalAlignment.Center;remove.Margin=new Thickness(4,0,0,0);remove.Click+=(_,_)=>{int index=store.IndexOf(item);store.Remove(item);if(index>=0)Removed?.Invoke(item,index);};DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
        if(item.IsImage){
            var thumb=new Border{Width=42,Height=28,CornerRadius=new CornerRadius(3),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,8,0),ClipToBounds=true,VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(thumb,Border.BorderBrushProperty,"Line");
            try{var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=120;image.StreamSource=new MemoryStream(item.Png!);image.EndInit();image.Freeze();thumb.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Top};}catch(Exception fault){Faults.Note("image preview",fault);}
            DockPanel.SetDock(thumb,Dock.Left);row.Children.Add(thumb);
            string state=item.State switch{"waiting" or "reading"=>"Reading text …","done"=>item.Recognized!.Replace('\n',' '),"empty"=>"No text found",_=>item.Recognized??"Text recognition failed"};
            var line=new TextBlock{FontSize=12,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,ToolTip=item.State=="done"?item.Recognized:null};
            var name=new Run("Screenshot "+item.Number){FontWeight=FontWeights.SemiBold};name.SetResourceReference(TextElement.ForegroundProperty,"Ink");var rest=new Run(" · "+state);rest.SetResourceReference(TextElement.ForegroundProperty,"Muted");line.Inlines.Add(name);line.Inlines.Add(rest);
            row.Children.Add(line);AutomationProperties.SetName(b,"Screenshot "+item.Number+" · "+state);
        }else{
            var text=new TextBlock{Text=item.Text!.Replace('\n',' '),FontSize=12,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,ToolTip=item.Text};AppTheme.Bind(text,TextBlock.ForegroundProperty,"Ink");row.Children.Add(text);AutomationProperties.SetName(b,"Text "+item.Number+": "+item.Text);
        }
        return b;
    }
}
