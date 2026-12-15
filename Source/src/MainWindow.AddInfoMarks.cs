using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace TkaScribe;

// 0.14.0.2 (user request 2026-12-09, design variant B): additional information leaves a small grey box in the transcript at the time it was
// added, as soon as its text is known: the time, "Additional information", the name, a small picture of the screenshot and four lines of
// its text in small type; "Show all" unfolds the whole text and a larger picture. Since 0.14.0.3 every entry of a meeting gets one, also
// added before Start or after Stop, and the same text is in the saved transcript and in copies (AdditionalInfo.Entry).
// ✕ on the entry removes its box; Clear all removes all; a new recording keeps the boxes of the earlier one.
internal sealed partial class MainWindow
{
    readonly Dictionary<AddInfoItem,TableRow> addInfoMarks=new();
    internal int AddInfoMarkCount=>addInfoMarks.Count;
    // Called on every change of the additional information.
    void UpdateAddInfoMarks(bool meeting){
        var items=addInfo.Items.Concat(screenNotes).ToList();
        foreach(var gone in addInfoMarks.Keys.Where(k=>!items.Contains(k)).ToList()){RemoveMark(addInfoMarks[gone]);addInfoMarks.Remove(gone);}
        if(meeting)foreach(var item in items.Where(i=>!addInfoMarks.ContainsKey(i)&&i.State is not ("waiting" or "reading")))ShowAddInfoMark(item);
    }
    static void RemoveMark(TableRow row){if(row.Parent is TableRowGroup g)g.Rows.Remove(row);}
    // Inserts the box before the first paragraph that started after the entry was added (else at the end).
    internal void ShowAddInfoMark(AddInfoItem item){
        if(tgroup==null)return;var row=AddInfoMark(item);addInfoMarks[item]=row;int at=RowAfter(item) is {} next?tgroup.Rows.IndexOf(next):-1;
        transcript.Children.Remove(placeholder);if(!transcript.Children.Contains(document))transcript.Children.Add(document);
        if(at<0)tgroup.Rows.Add(row);else tgroup.Rows.Insert(at,row);FollowLatest();
    }
    TableRow? RowAfter(AddInfoItem item)=>segments.Ordered.FirstOrDefault(e=>tlines.ContainsKey((e.sessionId,e.streamId,e.segmentId))&&Stamp(e)>item.Added) is {} e?tlines[(e.sessionId,e.streamId,e.segmentId)].Row:null;
    // Speech that began before an entry was added may be recognized after it: its paragraph then belongs above the box.
    void OrderAddInfoMarks(){
        if(addInfoMarks.Count==0||tgroup==null)return;var boxes=addInfoMarks.Values.ToHashSet();
        foreach(var (item,row) in addInfoMarks.OrderBy(m=>m.Key.Added)){
            if(row.Parent!=tgroup)continue;var next=RowAfter(item);var following=tgroup.Rows.Skip(tgroup.Rows.IndexOf(row)+1).FirstOrDefault(r=>!boxes.Contains(r));
            if(following==next)continue;
            tgroup.Rows.Remove(row);if(next==null)tgroup.Rows.Add(row);else tgroup.Rows.Insert(tgroup.Rows.IndexOf(next),row);
        }
    }
    // A new recording forgets which entries had a box (the boxes stay with the earlier transcript); Clear all removes them.
    void ForgetAddInfoMarks(bool remove){if(remove)foreach(var row in addInfoMarks.Values)RemoveMark(row);addInfoMarks.Clear();}
    TableRow AddInfoMark(AddInfoItem item,bool open=false){
        string label=item.IsScreen?"Screen "+item.Screen:item.IsImage?"Screenshot "+item.Number:"Text "+item.Number,text=AdditionalInfo.TextOf(item),kind=item.IsScreen?"Screen text":"Additional information";
        var box=new Border{Name="AddInfoMark",CornerRadius=new CornerRadius(6),Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,2,0,10),HorizontalAlignment=HorizontalAlignment.Left,MaxWidth=760};AppTheme.Bind(box,Border.BackgroundProperty,"Control");
        System.Windows.Automation.AutomationProperties.SetName(box,kind+" · "+label);
        var head=new TextBlock{FontFamily=AppTheme.UiFont,FontSize=12,Margin=new Thickness(0,0,0,3)};AppTheme.Bind(head,TextBlock.ForegroundProperty,"Muted");Typography.SetNumeralAlignment(head,FontNumeralAlignment.Tabular);
        head.Inlines.Add(new Run($"≈ {item.Added.ToLocalTime():HH:mm:ss}  ·  "));head.Inlines.Add(new Run(kind));head.Inlines.Add(new Run("  ·  "));head.Inlines.Add(new Run(label){FontWeight=FontWeights.SemiBold});
        // Smaller than the spoken text (about 80 %), following A−/A+.
        double size=Math.Max(10,Math.Round(settings.FontSize*.8)),line=Math.Round(size*1.36);
        var body=new TextBlock{Name="AddInfoMarkText",Text=text,FontSize=size,LineHeight=line,TextWrapping=TextWrapping.Wrap};AppTheme.Bind(body,TextBlock.ForegroundProperty,"Ink");
        double closed=4*line;
        var caption=new TextBlock{FontSize=12};AppTheme.Bind(caption,TextBlock.ForegroundProperty,"Accent");
        var more=new Button{Name="AddInfoMore",Content=caption,Padding=new Thickness(0),Margin=new Thickness(0,3,0,0),Cursor=Cursors.Hand,HorizontalAlignment=HorizontalAlignment.Left,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Focusable=true};
        var template=new ControlTemplate(typeof(Button));var presenter=new FrameworkElementFactory(typeof(ContentPresenter));var frame=new FrameworkElementFactory(typeof(Border));frame.SetValue(Border.BackgroundProperty,Brushes.Transparent);frame.AppendChild(presenter);template.VisualTree=frame;more.Template=template;
        Border? thumb=null;
        void Show(bool all){
            body.MaxHeight=all?double.PositiveInfinity:closed;caption.Text=all?"Show less ▴":"Show all ▾";more.ToolTip=all?"Show only the first lines":"Show the whole text and a larger picture";
            if(thumb!=null){thumb.Width=all?240:96;thumb.Height=all?150:60;}
        }
        more.Click+=(_,_)=>Show(body.MaxHeight<double.PositiveInfinity);
        var stack=new StackPanel();stack.Children.Add(head);var column=new StackPanel();column.Children.Add(body);column.Children.Add(more);
        // screen text: the screen image it was read from (it may have been removed after the video; then no picture)
        byte[]? picture=item.Png;if(picture==null&&item.ScreenImage is {Length:>0} file)try{if(File.Exists(file))picture=File.ReadAllBytes(file);}catch(Exception fault){Faults.Note("screen image preview",fault);}
        if(picture!=null){
            var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
            thumb=new Border{Name="AddInfoMarkImage",CornerRadius=new CornerRadius(3),BorderThickness=new Thickness(1),Margin=new Thickness(0,1,10,0),ClipToBounds=true,VerticalAlignment=VerticalAlignment.Top};AppTheme.Bind(thumb,Border.BorderBrushProperty,"Line");
            try{var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=480;image.StreamSource=new MemoryStream(picture);image.EndInit();image.Freeze();thumb.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Top};}catch(Exception fault){Faults.Note("image preview",fault);}
            grid.Children.Add(thumb);Grid.SetColumn(column,1);grid.Children.Add(column);stack.Children.Add(grid);
        }else stack.Children.Add(column);
        box.Child=stack;Show(open);
        // A short note without a picture needs no "Show all".
        if(thumb==null&&text.Split('\n').Length<=2&&text.Length<=160)more.Visibility=Visibility.Collapsed;
        var row=new TableRow();row.Cells.Add(new TableCell(new BlockUIContainer(box)));return row;
    }
    // UI test: the box sits between the paragraphs around the time it was added, waits for the text of a screenshot, unfolds, and goes
    // with ✕ and Clear all.
    internal async Task CheckAddInfoMarks(Action<bool,string> check){
        async Task Settle()=>await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);
        var sid=Guid.NewGuid();Apply(new(1,sid,0,900,1,"final",0,4000,"Before the note."));Apply(new(1,sid,0,901,1,"final",60000,64000,"After the note."));await Settle();
        try{
            var note=addInfo.AddText("Mark test: Kaiyuan Zhang");note.Added=currentStart.AddSeconds(30);await Settle();
            check(addInfoMarks.Count==0,"Without a recording no box is put into the transcript");
            addInfoMeetingForTest=true;UpdateAddInfoMarks(true);var row=addInfoMarks[note];int Row(int segment)=>tgroup!.Rows.IndexOf(tlines[(sid,0,segment)].Row);
            check(tgroup!.Rows.IndexOf(row)==Row(901)-1&&tgroup.Rows.IndexOf(row)>Row(900),"The box of an entry sits where it was added");
            Apply(new(1,sid,0,902,1,"final",29000,33000,"Late words."));await Settle();
            check(Row(902)<tgroup.Rows.IndexOf(row)&&tgroup.Rows.IndexOf(row)<Row(901),"Speech that began before the entry but is recognized later stays above its box");
            var shot=addInfo.AddPng(AdditionalInfoTestPng());shot.Added=currentStart.AddSeconds(40);UpdateAddInfoMarks(true);
            check(!addInfoMarks.ContainsKey(shot)&&shot.State=="waiting","A screenshot gets its box only when its text is read");
            shot.Recognized=PreviewOcr;shot.State="done";UpdateAddInfoMarks(true);await Settle();UpdateLayout();
            check(addInfoMarks.ContainsKey(shot),"Once its text is read, a screenshot gets its box");
            var box=(Border)((BlockUIContainer)addInfoMarks[shot].Cells[0].Blocks.FirstBlock).Child;var parts=Visuals(box).OfType<FrameworkElement>().ToList();
            var text=(TextBlock)parts.First(p=>p.Name=="AddInfoMarkText");var more=(Button)parts.First(p=>p.Name=="AddInfoMore");
            check(parts.Any(p=>p.Name=="AddInfoMarkImage")&&text.FontSize<settings.FontSize&&Math.Abs(text.MaxHeight-4*text.LineHeight)<.5,$"The box shows a small picture and four lines of the text in small type (image {parts.Any(p=>p.Name=="AddInfoMarkImage")}, size {text.FontSize}/{settings.FontSize}, max {text.MaxHeight}, line {text.LineHeight}, actual {text.ActualHeight})");
            more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Settle();UpdateLayout();check(double.IsPositiveInfinity(text.MaxHeight),"Show all unfolds the whole text");
            string copied=Text();int noteAt=copied.IndexOf("TEXT "+note.Number),shotAt=copied.IndexOf($"SCREENSHOT {shot.Number} (OCR)");
            check(copied.IndexOf("Before the note.")<noteAt&&copied.IndexOf("Late words.")<noteAt&&noteAt<shotAt&&shotAt<copied.IndexOf("After the note.")&&copied.Contains(AdditionalInfo.Separator),"A copied transcript has the entries at their time, between lines");
            savedSessions.Add(sid);try{var saved=ArchiveText();check(new[]{note,shot}.All(i=>saved.Any(e=>e.Added&&e.Start==i.Added)),"The saved transcript has the entries too");}finally{savedSessions.Remove(sid);}
            // 0.15.1.4: screen text gets a box and a block at its time, each block says it was not spoken and where it comes from
            AddScreenText(new ScreenText(currentStart.AddSeconds(50),2,"Quarterly plan\nRelease in March"));AddScreenText(new ScreenText(currentStart.AddSeconds(51),2,"10:41"));await Settle();
            var screen=screenNotes.Single();copied=Text();int screenAt=copied.IndexOf($"{AdditionalInfo.ScreenTitle} · SCREEN 2 (OCR)");
            check(addInfoMarks.ContainsKey(screen)&&shotAt<screenAt&&screenAt<copied.IndexOf("After the note.")&&copied.Contains("Not spoken: text read automatically from screen 2")&&copied.Contains("Not spoken: text that was added as additional material")&&copied.Contains("Not spoken: text recognized in a screenshot")&&!copied.Contains("10:41\n"),"Screen text is in the transcript at its time; every added block says it was not spoken and where it comes from; very short screen text is left out");
            check(!addInfo.Items.Contains(screen)&&addInfoPane!=null,"Screen text does not appear in the Additional information card");
            addInfo.Remove(note);await Settle();UpdateAddInfoMarks(true);check(!addInfoMarks.ContainsKey(note)&&row.Parent==null,"✕ on the entry removes its box");
        }finally{addInfoMeetingForTest=false;ForgetAddInfoMarks(true);screenNotes.Clear();addInfo.Clear();await Settle();}
    }
    static byte[] AdditionalInfoTestPng(){var bitmap=BitmapSource.Create(4,4,96,96,PixelFormats.Bgr32,null,new byte[64],16);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var memory=new MemoryStream();encoder.Save(memory);return memory.ToArray();}
    // Design preview (--addinfo m…): a box with sample text between the second and the last paragraph.
    internal const string PreviewOcr="Settings · General\nAppearance: Color scheme A · Orange/Blue · Light\nLayout: Normal / Compact\nAdditional information · read text in screenshots: While recording (at once)\nShared folder for transcripts, summaries and recordings: D:\\Meetings\nWindows startup & tray: start minimized, keep running in the tray\nRelease notes · Manual · Check for updates";
    void PreviewMark(bool open){
        if(tgroup==null||addInfo.Items.FirstOrDefault(i=>i.IsImage) is not {} shot)return;shot.Recognized=PreviewOcr;shot.Added=DateTimeOffset.Now.AddSeconds(-20);
        var row=AddInfoMark(shot,open);addInfoMarks[shot]=row;tgroup.Rows.Insert(Math.Max(0,tgroup.Rows.Count-1),row);
        Height=Math.Max(Height,open?1060:980);UpdateLayout();followTail=false;scroll.ScrollToTop();UpdateLayout();
    }
}
