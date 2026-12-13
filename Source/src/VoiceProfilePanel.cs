using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
namespace TkaScribe;

// Settings › Speakers: the speakers whose voices the program remembers (Portable/voice-profiles.json). People can be renamed (typing a name that
// exists merges both), deleted one by one or all at once, and the file can be shown in Explorer. Changes are saved at once, like model deletion.
// 0.12.2 (user decision 2026-12-02, variant B with A and C): one compact row per person with a short description, six small scales (pitch,
// melody, timbre, pace, pauses, clarity), a quality chip and the samples; "Details" opens a radar chart (optionally over a second person),
// the profile quality, the values and the learned stretches. From three people a table compares every pair of voices.
internal sealed class VoiceProfilePanel : StackPanel
{
    readonly Func<string,bool> confirm;readonly Func<bool> canPlay;readonly StackPanel rows=new();readonly StackPanel compare=new(){Name="VoiceComparison",Margin=new Thickness(0,4,0,8)};readonly TextBlock message=new(){FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
    readonly Button clear=new(){Name="ClearVoiceProfiles",Content="Delete all",Height=30,Padding=new Thickness(10,0,10,0),Margin=new Thickness(0,4,6,0)};
    // Details stay open across a refresh (rename, delete a stretch); the comparison person likewise.
    static readonly HashSet<Guid> open=[];static readonly Dictionary<Guid,Guid> comparedWith=[];
    internal int RowCount=>rows.Children.OfType<Grid>().Count();
    internal TextBox? NameBox(int index)=>rows.Children.OfType<Grid>().ElementAtOrDefault(index)?.Children.OfType<TextBox>().FirstOrDefault();
    internal Button? DeleteButton(int index)=>Row(index) is {} row?Below<Button>(row).FirstOrDefault(b=>b.Name.StartsWith("DeleteVoiceProfile")):null;
    internal Button? MergeButton(int index)=>Row(index) is {} row?Below<Button>(row).FirstOrDefault(b=>b.Name.StartsWith("MergeVoiceProfile")):null;
    internal Button ClearButton=>clear;internal string Message=>message.Text;
    static IEnumerable<T> Below<T>(DependencyObject root) where T:DependencyObject{foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){if(child is T t)yield return t;foreach(var deeper in Below<T>(child))yield return deeper;}}
    Grid? Row(int index)=>rows.Children.OfType<Grid>().ElementAtOrDefault(index);
    // Play buttons of a person (index from 0, one per saved sample).
    internal IReadOnlyList<Button> PlayButtons(int index)=>Row(index) is {} row?Below<Button>(row).Where(b=>b.Name.StartsWith("PlayVoiceProfile")).ToList():new List<Button>();
    internal ToggleButton? DetailsButton(int index)=>Row(index) is {} row?Below<ToggleButton>(row).FirstOrDefault(b=>b.Name.StartsWith("VoiceDetails")):null;
    internal FrameworkElement? DetailsPanel(int index)=>Row(index) is {} row?Below<FrameworkElement>(row).FirstOrDefault(b=>b.Name.StartsWith("VoiceDetailsPanel")):null;
    internal string QualityText(int index)=>Row(index) is {} row?Below<TextBlock>(row).FirstOrDefault(b=>b.Name=="VoiceQuality")?.Text??"":"";
    internal int ScaleCount(int index)=>Row(index) is {} row?Below<FrameworkElement>(row).Count(b=>b.Name=="VoiceScale"):0;
    internal int MarkerCount(int index)=>Row(index) is {} row?Below<FrameworkElement>(row).Count(b=>b.Name=="VoiceScaleMarker"):0;
    internal IReadOnlyList<string> ComparisonCells=>Below<TextBlock>(compare).Where(t=>t.Name=="VoicePairValue").Select(t=>t.Text).ToList();
    internal VoiceProfilePanel(Func<string,bool> confirm,Func<bool>? canPlay=null){
        this.confirm=confirm;this.canPlay=canPlay??(()=>true);Margin=new Thickness(0,0,0,12);
        var heading=new TextBlock{Text="Speaker profiles",FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)};Children.Add(heading);
        var intro=new TextBlock{Text="Voices of the speakers you named are remembered. In the next meeting a known voice is suggested in grey until you confirm it. Rename or delete people, samples and single learned stretches here; changes apply at once. The six traits are rough estimates from short samples and the transcript on fixed scales (the light band is the usual range); they help to tell people apart and are not used to match voices.",FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};AppTheme.Bind(intro,TextBlock.ForegroundProperty,"Muted");Children.Add(intro);
        AppTheme.Bind(message,TextBlock.ForegroundProperty,"Muted");Children.Add(message);Children.Add(rows);Children.Add(compare);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};buttons.Children.Add(clear);
        var show=new Button{Name="ShowVoiceProfileFile",Content="Show file",Height=30,Padding=new Thickness(10,0,10,0),Margin=new Thickness(0,4,6,0)};show.Click+=(_,_)=>ShowFile();buttons.Children.Add(show);
        var reload=new Button{Name="ReloadVoiceProfiles",Content="Reload",Height=30,Padding=new Thickness(10,0,10,0),Margin=new Thickness(0,4,0,0),ToolTip="Read voice-profiles.json again (after editing it by hand)"};reload.Click+=(_,_)=>{VoiceProfiles.Reset();Refresh();};buttons.Children.Add(reload);Children.Add(buttons);
        clear.Click+=(_,_)=>{var store=VoiceProfiles.Shared;if(store.Profiles.Count==0||!confirm($"Delete all {store.Profiles.Count} speaker profiles? The program forgets these voices. Recordings and transcripts stay as they are."))return;store.Clear();Persist(store);Refresh();};
        Refresh();
    }
    // How much speech a person's voice print rests on: more speech, more reliable suggestions.
    static string Reliability(double minutes)=>minutes<1?"still learning":minutes<5?"usable":"well known";
    static string Summary(VoiceProfile p){
        double minutes=p.Variants.Sum(v=>v.Seconds)/60;var updated=p.Variants.Count==0?p.Created:p.Variants.Max(v=>v.Updated);
        return $"{p.Variants.Count} variant{(p.Variants.Count==1?"":"s")} · {minutes:0.#} min of speech · {Reliability(minutes)} · updated {updated.LocalDateTime:d}";
    }
    static TextBlock Muted(string text,double top=0){var block=new TextBlock{Text=text,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,top,0,0)};AppTheme.Bind(block,TextBlock.ForegroundProperty,"Muted");return block;}
    static string Number(double v)=>v.ToString("0.00",System.Globalization.CultureInfo.CurrentCulture);
    // The quality chip of a row: what most needs attention, otherwise that the voice is easy to tell apart.
    static (string Text,bool Warn,string Tip) Quality(VoiceProfiles store,VoiceProfile p){
        double minutes=VoiceProfiles.SpeechMinutes(p);var near=store.Nearest(p);var (_,outlier)=VoiceProfiles.Consistency(p);
        if(minutes<2)return ("little speech",true,$"{minutes:0.#} min of speech · suggestions get more reliable from about 2 minutes");
        if(near is {} n&&n.Similarity>=VoiceProfiles.ConfusableAt)return ("similar to "+n.Other.Name,true,$"The voices of {p.Name} and {n.Other.Name} are very similar ({Number(n.Similarity)}) · they may be confused. More speech or deleting a stretch that does not belong usually helps. If both are the same person, recorded differently, use Merge into ….");
        if(outlier!=null)return ("check a stretch",true,"One learned stretch fits this voice clearly worse than the others · it is marked in the details");
        return store.Profiles.Count>1?("easy to tell apart",false,near is {} m?$"Most similar: {m.Other.Name} ({Number(m.Similarity)})":""):(Reliability(minutes),false,"");
    }
    static Border Chip(string text,bool warn,string tip){
        var label=new TextBlock{Name="VoiceQuality",Text=text,FontSize=12,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(label,TextBlock.ForegroundProperty,warn?"AttentionText":"Accent");
        var chip=new Border{Child=label,CornerRadius=new CornerRadius(9),Padding=new Thickness(8,1,8,2),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center,ToolTip=tip.Length>0?tip:null};AppTheme.Bind(chip,Border.BackgroundProperty,warn?"OrangeMuted":"Selection");
        System.Windows.Automation.AutomationProperties.SetName(chip,"Profile quality: "+text);return chip;
    }
    // A small fixed scale: the usual range as a light band and the person's value as a marker; the value with its unit in the tooltip.
    static Grid MiniScale(VoiceTraits.Scale scale,double? value,string? text){
        var line=new Grid{Name="VoiceScale",Margin=new Thickness(0,2,14,2),Focusable=true,ToolTip=$"{scale.Name}: "+(text??"not measured yet")+$" · {scale.Low} ← → {scale.High}"};System.Windows.Automation.AutomationProperties.SetName(line,$"{scale.Name}: "+(text??"not measured yet"));
        line.ColumnDefinitions.Add(new(){Width=new(56)});line.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star),MinWidth=50});
        var label=Muted(scale.Name);label.FontSize=12;label.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(label);
        var track=new Grid{Height=10,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(track,1);
        var back=new Border{Height=6,CornerRadius=new CornerRadius(3)};AppTheme.Bind(back,Border.BackgroundProperty,"Line");track.Children.Add(back);
        double Part(double v)=>Math.Max(.0001,v);double lo=scale.Position(scale.BandLow),hi=scale.Position(scale.BandHigh);
        var band=new Grid();band.ColumnDefinitions.Add(new(){Width=new(Part(lo),GridUnitType.Star)});band.ColumnDefinitions.Add(new(){Width=new(Part(hi-lo),GridUnitType.Star)});band.ColumnDefinitions.Add(new(){Width=new(Part(1-hi),GridUnitType.Star)});
        var range=new Border{Height=6,CornerRadius=new CornerRadius(3),Opacity=.35};AppTheme.Bind(range,Border.BackgroundProperty,"Accent");Grid.SetColumn(range,1);band.Children.Add(range);track.Children.Add(band);
        if(value is double v){double at=scale.Position(v);var spot=new Grid();spot.ColumnDefinitions.Add(new(){Width=new(Part(at),GridUnitType.Star)});spot.ColumnDefinitions.Add(new(){Width=GridLength.Auto});spot.ColumnDefinitions.Add(new(){Width=new(Part(1-at),GridUnitType.Star)});
            var marker=new Border{Name="VoiceScaleMarker",Width=8,Height=8,CornerRadius=new CornerRadius(4),Margin=new Thickness(-4,0,-4,0),BorderThickness=new Thickness(1.5)};AppTheme.Bind(marker,Border.BackgroundProperty,"Accent");AppTheme.Bind(marker,Border.BorderBrushProperty,"Card");Grid.SetColumn(marker,1);spot.Children.Add(marker);track.Children.Add(spot);}
        line.Children.Add(track);return line;
    }
    // Radar chart of the six traits on the same fixed scales: the usual range as a light ring, the person filled, a second person dashed.
    internal static Canvas Radar(VoiceProfile p,VoiceProfile? other,double size=210){
        var canvas=new Canvas{Name="VoiceRadar",Width=size,Height=size};double c=size/2,r=size/2-40;int n=VoiceTraits.Scales.Length;
        Point At(int i,double v){double a=-Math.PI/2+i*2*Math.PI/n;return new Point(c+Math.Cos(a)*r*v,c+Math.Sin(a)*r*v);}
        Polygon Poly(Func<int,double> value){var poly=new Polygon();for(int i=0;i<n;i++)poly.Points.Add(At(i,value(i)));return poly;}
        var usual=Poly(i=>VoiceTraits.Scales[i].Position(VoiceTraits.Scales[i].BandHigh));usual.SetResourceReference(Shape.FillProperty,"Selection");canvas.Children.Add(usual);
        var inner=Poly(i=>VoiceTraits.Scales[i].Position(VoiceTraits.Scales[i].BandLow));inner.SetResourceReference(Shape.FillProperty,"Card");canvas.Children.Add(inner);
        foreach(double ring in new[]{.5,1.0}){var g=Poly(_=>ring);g.Fill=Brushes.Transparent;g.StrokeThickness=1;g.SetResourceReference(Shape.StrokeProperty,"Line");canvas.Children.Add(g);}
        for(int i=0;i<n;i++){var end=At(i,1);var spoke=new Line{X1=c,Y1=c,X2=end.X,Y2=end.Y,StrokeThickness=1};spoke.SetResourceReference(Shape.StrokeProperty,"Line");canvas.Children.Add(spoke);
            var label=new TextBlock{Text=VoiceTraits.Scales[i].Name,FontSize=12};AppTheme.Bind(label,TextBlock.ForegroundProperty,"Muted");label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));var at=At(i,1.2);Canvas.SetLeft(label,Math.Clamp(at.X-label.DesiredSize.Width/2,0,size-label.DesiredSize.Width));Canvas.SetTop(label,Math.Clamp(at.Y-label.DesiredSize.Height/2,0,size-label.DesiredSize.Height));canvas.Children.Add(label);}
        Func<int,double> Of(VoiceProfile q){var values=q.Traits.Values();return i=>values[i] is double v?VoiceTraits.Scales[i].Position(v):0;}
        if(other!=null){var dashed=Poly(Of(other));dashed.Fill=Brushes.Transparent;dashed.StrokeThickness=1.5;dashed.StrokeDashArray=new DoubleCollection{4,3};dashed.SetResourceReference(Shape.StrokeProperty,"AttentionText");dashed.Name="VoiceRadarOther";canvas.Children.Add(dashed);}
        var fill=Poly(Of(p));fill.SetResourceReference(Shape.FillProperty,"Accent");fill.Opacity=.22;canvas.Children.Add(fill);
        var outline=Poly(Of(p));outline.Fill=Brushes.Transparent;outline.StrokeThickness=2;outline.SetResourceReference(Shape.StrokeProperty,"Accent");outline.Name="VoiceRadarShape";canvas.Children.Add(outline);
        System.Windows.Automation.AutomationProperties.SetName(canvas,$"Radar chart of the voice of {p.Name}"+(other!=null?$" compared with {other.Name}":""));
        return canvas;
    }
    static Grid Bar(string caption,double share,bool warn,string text){
        var line=new Grid{Margin=new Thickness(0,3,0,0)};line.ColumnDefinitions.Add(new(){Width=new(104)});line.ColumnDefinitions.Add(new(){Width=new(90)});line.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        line.Children.Add(Muted(caption));var track=new Border{Height=6,CornerRadius=new CornerRadius(3),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};AppTheme.Bind(track,Border.BackgroundProperty,"Line");Grid.SetColumn(track,1);line.Children.Add(track);
        var fill=new Border{Height=6,CornerRadius=new CornerRadius(3),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,Width=Math.Max(3,82*Math.Clamp(share,0,1))};AppTheme.Bind(fill,Border.BackgroundProperty,warn?"Orange":"Accent");Grid.SetColumn(fill,1);line.Children.Add(fill);
        var value=Muted(text);value.TextWrapping=TextWrapping.NoWrap;value.TextTrimming=TextTrimming.CharacterEllipsis;value.ToolTip=text;Grid.SetColumn(value,2);line.Children.Add(value);return line;
    }
    // Everything else about one person, shown with Details: radar chart, values, quality, language, learned stretches, variants.
    FrameworkElement Details(VoiceProfiles store,VoiceProfile p,double peak,int index){
        var panel=new StackPanel{Name="VoiceDetailsPanel"+index,Margin=new Thickness(0,6,0,4),Visibility=open.Contains(p.Id)?Visibility.Visible:Visibility.Collapsed};
        var top=new WrapPanel();panel.Children.Add(top);
        var left=new StackPanel{Margin=new Thickness(0,0,18,6)};var chart=new ContentControl{Focusable=false};left.Children.Add(chart);
        var others=store.Profiles.Where(o=>!ReferenceEquals(o,p)).OrderBy(o=>o.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        VoiceProfile? Compared()=>comparedWith.TryGetValue(p.Id,out var id)?others.FirstOrDefault(o=>o.Id==id):null;
        chart.Content=Radar(p,Compared());
        if(others.Length>0){
            var choose=new ComboBox{Name="VoiceCompare"+index,Width=150,Margin=new Thickness(0,4,0,0),HorizontalAlignment=HorizontalAlignment.Center};choose.Items.Add("Compare with nobody");foreach(var o in others)choose.Items.Add(o.Name);
            System.Windows.Automation.AutomationProperties.SetName(choose,"Compare the voice of "+p.Name+" with");choose.SelectedIndex=Compared() is {} c?Array.IndexOf(others,c)+1:0;
            choose.SelectionChanged+=(_,_)=>{if(choose.SelectedIndex<=0)comparedWith.Remove(p.Id);else comparedWith[p.Id]=others[choose.SelectedIndex-1].Id;chart.Content=Radar(p,Compared());};left.Children.Add(choose);
        }
        top.Children.Add(left);
        var right=new StackPanel{MinWidth=260,MaxWidth=420};top.Children.Add(right);
        var values=p.Traits.Texts();for(int i=0;i<VoiceTraits.Scales.Length;i++){
            var line=new Grid{Margin=new Thickness(0,2,0,0)};line.ColumnDefinitions.Add(new(){Width=new(64)});line.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
            line.Children.Add(Muted(VoiceTraits.Scales[i].Name));var value=Muted(values[i]??"not measured yet");Grid.SetColumn(value,1);line.Children.Add(value);right.Children.Add(line);}
        var t=p.Traits;if(t.Languages.Count>0){double total=t.Languages.Values.Sum();right.Children.Add(Muted("Language  "+string.Join(" · ",t.Languages.OrderByDescending(l=>l.Value).Select(l=>total>0&&t.Languages.Count>1?$"{l.Key} {l.Value/total:P0}":l.Key)),3));}
        // profile quality
        right.Children.Add(Muted("Profile quality",8));
        double minutes=VoiceProfiles.SpeechMinutes(p);right.Children.Add(Bar("Amount of speech",minutes/10,minutes<2,$"{minutes:0.#} min"+(minutes<2?" · more speech helps":"")));
        var (mean,outlier)=VoiceProfiles.Consistency(p);right.Children.Add(Bar("Consistency",mean,mean<VoiceProfiles.ConsistentAt||outlier!=null,p.Segments.Count<2?"one stretch so far":Number(mean)+(outlier!=null?" · one stretch fits worse":"")));
        if(store.Nearest(p) is {} near)right.Children.Add(Bar("Distinctness",1-near.Similarity,near.Similarity>=VoiceProfiles.ConfusableAt,$"closest: {near.Other.Name} {Number(near.Similarity)}"));
        if(p.Segments.Count>0){
            panel.Children.Add(Muted("Learned from · listen and delete what does not belong to this person (another voice, several people); the voice print is then computed again",8));
            int s=0;foreach(var segment in p.Segments.OrderByDescending(x=>x.Added).ToArray()){
                s++;var line=new Grid{Margin=new Thickness(0,3,0,0)};line.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});line.ColumnDefinitions.Add(new(){Width=GridLength.Auto});line.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                string where=string.IsNullOrWhiteSpace(segment.Device)?segment.Source:segment.Source+" · "+segment.Device;bool odd=ReferenceEquals(segment,outlier);
                var label=Muted((odd?"Fits worst · ":"")+(segment.Combined?$"Earlier meetings (combined) · {where} · {segment.Seconds/60:0.#} min":$"{segment.Added.LocalDateTime:g} · {where} · {segment.Seconds:0} s of speech"));label.TextTrimming=TextTrimming.CharacterEllipsis;label.TextWrapping=TextWrapping.NoWrap;label.ToolTip=label.Text;label.VerticalAlignment=VerticalAlignment.Center;if(odd)AppTheme.Bind(label,TextBlock.ForegroundProperty,"AttentionText");line.Children.Add(label);
                if(store.SegmentPath(segment) is {} clip&&File.Exists(clip)){var listen=new Button{Name=$"PlayVoiceSegment{index}_{s}",Content=Iconography.Create("\uE768",16),Width=30,Height=30,Padding=new Thickness(0),Margin=new Thickness(6,0,0,0),ToolTip="Listen to this stretch"};System.Windows.Automation.AutomationProperties.SetName(listen,$"Play learned segment {s} of {p.Name}");listen.Click+=(_,_)=>{if(!canPlay()){message.Text="Samples cannot be played while recording · the sound would be transcribed.";return;}message.Text="";VoiceSnippet.PlayFile(clip);};Grid.SetColumn(listen,1);line.Children.Add(listen);}
                var drop=new Button{Name=$"DeleteVoiceSegment{index}_{s}",Content=Iconography.Create("\uE711",16),Width=30,Height=30,Padding=new Thickness(0),Margin=new Thickness(4,0,0,0),ToolTip="Delete this stretch from the voice print"};System.Windows.Automation.AutomationProperties.SetName(drop,$"Delete learned segment {s} of {p.Name}");Grid.SetColumn(drop,2);
                var id=segment.Id;drop.Click+=(_,_)=>{if(!confirm($"Delete this stretch from the voice of “{p.Name}”? The voice print is computed again from the rest."))return;var current=VoiceProfiles.Shared;if(current.DeleteSegment(p,id))Persist(current);Refresh();};line.Children.Add(drop);
                panel.Children.Add(line);
            }
        }
        if(p.Variants.Count>0)panel.Children.Add(Muted("Heard through",6));
        foreach(var v in p.Variants.OrderByDescending(v=>v.Seconds)){
            var line=new Grid{Margin=new Thickness(0,3,0,0)};line.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});line.ColumnDefinitions.Add(new(){Width=new(100)});line.ColumnDefinitions.Add(new(){Width=new(62)});
            string where=string.IsNullOrWhiteSpace(v.Device)?v.Source:v.Source+" · "+v.Device;
            var label=Muted(where.Length>0?where:"Unknown source");label.TextTrimming=TextTrimming.CharacterEllipsis;label.TextWrapping=TextWrapping.NoWrap;label.ToolTip=where;
            var track=new Border{Height=6,CornerRadius=new CornerRadius(3),Margin=new Thickness(6,0,6,0),VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(track,Border.BackgroundProperty,"Line");Grid.SetColumn(track,1);
            var bar=new Border{Height=6,CornerRadius=new CornerRadius(3),Margin=new Thickness(6,0,6,0),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Width=Math.Max(4,88*Math.Min(1,v.Seconds/peak))};AppTheme.Bind(bar,Border.BackgroundProperty,"Accent");Grid.SetColumn(bar,1);
            var amount=Muted($"{v.Seconds/60:0.#} min");amount.TextAlignment=TextAlignment.Right;Grid.SetColumn(amount,2);
            line.Children.Add(label);line.Children.Add(track);line.Children.Add(bar);line.Children.Add(amount);panel.Children.Add(line);
        }
        return panel;
    }
    // Asks first: merging cannot be undone (the stretches of both people are mixed into one voice print).
    internal void MergeInto(string name,string target){
        if(!confirm($"Merge “{name}” into “{target}”?\n\nUse this when both are the same person, only recorded differently (far from the microphone, close to it, with a headset or through the computer audio). Every learned stretch and sample of “{name}” goes to “{target}”, the voice print is computed again and “{name}” is removed. This cannot be undone."))return;
        var current=VoiceProfiles.Shared;if(!current.Merge(name,target)){message.Text=$"“{name}” could not be merged into “{target}”.";return;}
        Persist(current);var merged=current.Profiles.FirstOrDefault(p=>string.Equals(p.Name,target,StringComparison.OrdinalIgnoreCase));Refresh();
        if(message.Text.Length==0&&merged!=null)message.Text=$"“{name}” merged into “{target}” · {merged.Variants.Count} variant{(merged.Variants.Count==1?"":"s")} of the voice";
    }
    void Persist(VoiceProfiles store){try{store.Save();message.Text="";}catch(Exception ex){message.Text="Could not save the speaker profiles: "+ex.Message;}}
    internal void Refresh(){
        var store=VoiceProfiles.Shared;rows.Children.Clear();compare.Children.Clear();
        if(store.Problem!=null){message.Text="The voice profiles are not used: "+store.Problem+". The file stays untouched; fix or delete it, then press Reload.";clear.IsEnabled=false;return;}
        if(message.Text.StartsWith("The voice profiles are not used"))message.Text="";
        clear.IsEnabled=store.Profiles.Count>0;
        if(store.Profiles.Count==0){message.Text=message.Text.Length>0?message.Text:"No speaker profile yet. Name a speaker in a meeting and the voice is remembered after Stop.";return;}
        if(message.Text.StartsWith("No speaker profile yet"))message.Text="";
        if(store.FillMissingTraits()>0)Persist(store);
        int index=0;double peak=Math.Max(60,store.Profiles.SelectMany(p=>p.Variants).Select(v=>v.Seconds).DefaultIfEmpty(0).Max());
        var people=store.Profiles.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        foreach(var profile in people){
            string name=profile.Name;index++;
            var grid=new Grid{Margin=new Thickness(0,0,0,10)};grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});for(int r=0;r<4;r++)grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
            var box=new TextBox{Name="VoiceProfileName"+index,Text=name,MaxLength=30,Height=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,2,6,2)};System.Windows.Automation.AutomationProperties.SetName(box,"Name of speaker profile "+name);
            void Commit(){string text=box.Text.Trim();if(text.Length==0||text==name){box.Text=name;return;}var current=VoiceProfiles.Shared;if(!current.Rename(name,text)){box.Text=name;return;}Persist(current);Refresh();}
            box.LostFocus+=(_,_)=>{if(box.Text.Trim()!=name)Commit();};box.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){Commit();e.Handled=true;}else if(e.Key==Key.Escape){box.Text=name;e.Handled=true;}};
            var delete=new Button{Name="DeleteVoiceProfile"+index,Content="Delete",Height=30,Padding=new Thickness(10,0,10,0),Margin=new Thickness(6,0,0,0)};System.Windows.Automation.AutomationProperties.SetName(delete,"Delete speaker profile "+name);Grid.SetColumn(delete,1);
            delete.Click+=(_,_)=>{if(!confirm($"Delete the speaker profile “{name}”? The program forgets this voice."))return;var current=VoiceProfiles.Shared;current.Remove(name);Persist(current);Refresh();};
            // 0.12.7: "Merge into …" lists the other people, the most similar voice first; the same person heard under other conditions
            // (distance to the microphone, headset, computer audio) becomes one profile with several variants.
            var commands=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};Grid.SetColumn(commands,1);
            if(store.Profiles.Count>1){
                var merge=new Button{Name="MergeVoiceProfile"+index,Content="Merge into …",Height=30,Padding=new Thickness(10,0,10,0),Margin=new Thickness(6,0,0,0),ToolTip="Same person as another profile, only recorded differently (far from the microphone, headset, computer audio)? Merge it into that person."};
                System.Windows.Automation.AutomationProperties.SetName(merge,"Merge speaker profile "+name+" into another person");
                var menu=new ContextMenu{Name="MergeVoiceProfileMenu"+index,PlacementTarget=merge,Placement=PlacementMode.Bottom};
                foreach(var other in store.Profiles.Where(o=>!ReferenceEquals(o,profile)).OrderByDescending(o=>VoiceProfiles.Similarity(profile,o)).ThenBy(o=>o.Name,StringComparer.CurrentCultureIgnoreCase)){
                    string target=other.Name;double similarity=VoiceProfiles.Similarity(profile,other);var item=new MenuItem{Header=$"{target}  ·  similarity {Number(similarity)}",Tag=target};
                    item.Click+=(_,_)=>MergeInto(name,target);menu.Items.Add(item);
                }
                merge.ContextMenu=menu;merge.Click+=(_,_)=>{menu.PlacementTarget=merge;menu.IsOpen=true;};commands.Children.Add(merge);
            }
            commands.Children.Add(delete);Grid.SetColumn(delete,0);
            // second line: description and summary on the left; quality, samples and Details on the right
            var line=new DockPanel{Margin=new Thickness(2,5,0,0)};Grid.SetRow(line,1);Grid.SetColumnSpan(line,2);
            var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};DockPanel.SetDock(actions,Dock.Right);line.Children.Add(actions);
            var (quality,warn,tip)=Quality(store,profile);actions.Children.Add(Chip(quality,warn,tip));
            var samples=store.SamplesOf(profile);
            for(int n=0;n<samples.Count;n++){
                var sample=samples[n];int number=n+1;var play=new Button{Name=$"PlayVoiceProfile{index}_{number}",Content="▶ "+number,Height=30,Padding=new Thickness(8,0,8,0),Margin=new Thickness(4,0,0,0),ToolTip=$"Listen to sample {number} ({sample.Seconds:0.#} s)"};System.Windows.Automation.AutomationProperties.SetName(play,$"Play sample {number} of {name}");
                play.Click+=(_,_)=>{if(!canPlay()){message.Text="Samples cannot be played while recording · the sound would be transcribed.";return;}if(VoiceProfiles.Shared.SamplePath(sample) is {} file&&File.Exists(file)){message.Text="";VoiceSnippet.PlayFile(file);}};actions.Children.Add(play);
                var drop=new Button{Name=$"DeleteVoiceSample{index}_{number}",Content=Iconography.Create("\uE711",16),Width=30,Height=30,Padding=new Thickness(0),Margin=new Thickness(2,0,0,0),ToolTip=$"Delete sample {number}"};System.Windows.Automation.AutomationProperties.SetName(drop,$"Delete sample {number} of {name}");
                drop.Click+=(_,_)=>{if(!confirm($"Delete sample {number} of “{name}”?"))return;var current=VoiceProfiles.Shared;if(current.DeleteSample(profile,sample))Persist(current);Refresh();};actions.Children.Add(drop);
            }
            var details=new ToggleButton{Name="VoiceDetails"+index,Content="Details",Height=30,Padding=new Thickness(10,0,10,0),Margin=new Thickness(8,0,0,0),IsChecked=open.Contains(profile.Id),ToolTip="Radar chart, values, profile quality and the learned stretches"};System.Windows.Automation.AutomationProperties.SetName(details,"Details of "+name);actions.Children.Add(details);
            var words=new StackPanel();string description=profile.Traits.Description();if(description.Length>0){var d=new TextBlock{Text=description,FontSize=12,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};AppTheme.Bind(d,TextBlock.ForegroundProperty,"Ink");words.Children.Add(d);}words.Children.Add(Muted(Summary(profile)));line.Children.Add(words);
            // third line: the six small scales, three per row
            var scales=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(2,4,0,0)};Grid.SetRow(scales,2);Grid.SetColumnSpan(scales,2);
            var values=profile.Traits.Values();var texts=profile.Traits.Texts();for(int i=0;i<VoiceTraits.Scales.Length;i++)scales.Children.Add(MiniScale(VoiceTraits.Scales[i],values[i],texts[i]));
            var info=Details(store,profile,peak,index);Grid.SetRow(info,3);Grid.SetColumnSpan(info,2);
            var id=profile.Id;details.Checked+=(_,_)=>{open.Add(id);info.Visibility=Visibility.Visible;};details.Unchecked+=(_,_)=>{open.Remove(id);info.Visibility=Visibility.Collapsed;};
            grid.Children.Add(box);grid.Children.Add(commands);grid.Children.Add(line);grid.Children.Add(scales);grid.Children.Add(info);rows.Children.Add(grid);
        }
        if(people.Length>=3)Comparison(people);
    }
    // From three people: every pair of voices with its similarity; pairs from 0.60 are marked as likely to be confused.
    void Comparison(VoiceProfile[] people){
        compare.Children.Add(new TextBlock{Text="How well the voices can be told apart",FontSize=14,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,4,0,2)});
        compare.Children.Add(Muted($"Similarity of the voice prints of every pair (1 = the same voice). From {Number(VoiceProfiles.ConfusableAt)} two people may be confused; from {Number(VoiceProfiles.SimilarAt)} they are similar. Start values, still to be checked against real meetings.",0));
        var table=new Grid{Margin=new Thickness(0,6,0,0),HorizontalAlignment=HorizontalAlignment.Left};int n=people.Length;
        for(int i=0;i<=n;i++){table.ColumnDefinitions.Add(new(){Width=i==0?GridLength.Auto:new(58)});table.RowDefinitions.Add(new(){Height=new(i==0?22:30)});}
        for(int i=0;i<n;i++){
            var head=new TextBlock{Text=people[i].Name,FontSize=12,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,ToolTip=people[i].Name};Grid.SetColumn(head,i+1);table.Children.Add(head);
            var side=new TextBlock{Text=people[i].Name,FontSize=12,FontWeight=FontWeights.SemiBold,MaxWidth=120,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};Grid.SetRow(side,i+1);table.Children.Add(side);
            for(int j=0;j<n;j++){
                double s=i==j?1:VoiceProfiles.Similarity(people[i],people[j]);string key=i==j?"Card":s>=VoiceProfiles.ConfusableAt?"OrangeMuted":s>=VoiceProfiles.SimilarAt?"Selection":"Control";
                var value=new TextBlock{Name=i==j?"":"VoicePairValue",Text=i==j?"–":Number(s),FontFamily=AppTheme.UiFont,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};AppTheme.Bind(value,TextBlock.ForegroundProperty,s>=VoiceProfiles.ConfusableAt&&i!=j?"AttentionText":"Ink");
                var cell=new Border{Child=value,CornerRadius=new CornerRadius(4),Margin=new Thickness(2),ToolTip=i==j?null:$"{people[i].Name} and {people[j].Name}: {Number(s)}"+(s>=VoiceProfiles.ConfusableAt?" · may be confused":s>=VoiceProfiles.SimilarAt?" · similar":" · easy to tell apart")};AppTheme.Bind(cell,Border.BackgroundProperty,key);
                if(i==j){cell.BorderThickness=new Thickness(1);AppTheme.Bind(cell,Border.BorderBrushProperty,"Line");}
                Grid.SetRow(cell,i+1);Grid.SetColumn(cell,j+1);table.Children.Add(cell);
            }
        }
        var scroll=new ScrollViewer{Content=table,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};compare.Children.Add(scroll);
    }
    void ShowFile(){
        try{string path=VoiceProfiles.Shared.FilePath;if(File.Exists(path))Process.Start(new ProcessStartInfo("explorer.exe"){ArgumentList={"/select,"+path},UseShellExecute=false});else Process.Start(new ProcessStartInfo("explorer.exe"){ArgumentList={System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!},UseShellExecute=false});}
        catch(Exception ex){message.Text="Could not open Explorer: "+ex.Message;}
    }
}
