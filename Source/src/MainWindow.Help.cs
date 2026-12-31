using System.Windows;
using System.Windows.Controls;
namespace TkaScribe;

// 0.12.6: Scribe Helper. The figure sits at the right end of the status row (beside the Transcription chip; above the version since 0.12.8) and opens
// the help chat. The assistant and its summary model are made on the first question only.
// 0.12.7: the chat is a panel inside the main window, right above the figure (bottom right); closing it starts the next conversation empty.
internal sealed partial class MainWindow
{
    HelpAssistant? helpAssistant;HelpPanel? helpPanel;Grid helpLayer=null!;Button helperButton=null!;
    internal HelpPanel? HelpChat=>helpPanel;internal Button HelperButton=>helperButton;
    internal bool HelpOpen=>helpPanel?.Visibility==Visibility.Visible;
    internal HelpAssistant HelpService=>helpAssistant??=CreateHelpAssistant();
    // Tests catch "Go to setting" here instead of opening the modal settings window.
    internal Action<int>? OpenSettingsForTest;
    HelpAssistant CreateHelpAssistant(){var made=new HelpAssistant(settings);Closed+=async(_,_)=>{try{await made.DisposeAsync();}catch{}};return made;}
    // The figure opens the panel; a second click closes it (like ✕ and Esc).
    internal void ToggleHelp(){if(HelpOpen)CloseHelp();else OpenHelp();}
    internal void OpenHelp(){
        try{
            if(helpPanel==null){helpPanel=new HelpPanel(HelpService,CloseHelp,page=>{if(OpenSettingsForTest!=null)OpenSettingsForTest(page);else Settings(helperButton,page);}){HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Visibility=Visibility.Collapsed};Panel.SetZIndex(helpPanel,50);helpLayer.Children.Add(helpPanel);helpLayer.SizeChanged+=(_,_)=>PlaceHelp();}
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            helpPanel.Visibility=Visibility.Visible;PlaceHelp();helpPanel.FocusQuestion();helpPanel.ShowModel();_=HelpService.Prepare(); // 0.14.0.0: loaded when the helper opens
        }catch(Exception ex){SetStatus("Scribe Helper: "+ex.Message);}
    }
    internal void CloseHelp(){
        if(helpPanel==null)return;bool focused=helpPanel.IsKeyboardFocusWithin;helpPanel.Reset();helpPanel.Visibility=Visibility.Collapsed;if(focused)helperButton.Focus();_=HelpService.Release(); // 0.14.0.0: unloaded when it closes
    }
    // 0.12.7.4 (user request 2026-12-04): the figure walks only above the right end of the footer, its right edge level with it.
    // 0.12.8 (user decision 2026-12-04): the clock is gone. 0.12.8.1: the box has a fixed HelperBot.StageWidth (the line the figure walks on
    // and room for the speech bubble on both sides) and sits above the right end of the version. Runs whenever the version or the status row changes size.
    // 0.12.8.2 (user request 2026-12-04): the figure stands in the footer grid right above the version, its feet level with the bottom of the
    // status line ("Ready · Start begins recording") and so with "Local summaries · Ready" of the summary column. The negative top margin lets it
    // reach up beside the model chips without making the status line taller.
    Button? versionButton;
    internal FrameworkElement? HelperAnchor=>versionButton;
    // 0.12.9.8 (user decision 2026-12-07, variant H1): the figure walks on the bottom line of the transcript frame, near its right end,
    // with a transparent background; its own line is not drawn. Its feet stand on the frame line (FrameLineGap).
    readonly Grid transcriptFrame=new(){Name="TranscriptFrame"};
    internal Grid TranscriptFrame=>transcriptFrame;
    // 0.12.9.17 (user request 2026-12-08): the figure walks in the header right beside the logo, on the line where the header meets the window
    // below (HeaderDivider), no longer on the transcript frame. Button border 1 + padding 1 below the stage and the header padding 6: the button
    // reaches HeaderLineGap below the header content, so the last stage row lies on the divider and the feet stand on it.
    // 0.12.9.18 (user request 2026-12-08): it walks at the right of the header, right before the Simple/Extended switch (its box flush with the switch).
    internal const double HelperSwitchGap=0,HeaderLineGap=9; // the box holds room for the speech bubble on both sides, so it may touch the switch
    StackPanel? headerTrail;
    void HelperInFooter(Grid foot){
        var helper=helperButton=HelperBot.Button(ToggleHelp);helper.HorizontalAlignment=HorizontalAlignment.Left;helper.VerticalAlignment=VerticalAlignment.Bottom;
        ((HelperBot)helper.Content).ShowLine=false;
        helper.Margin=new Thickness(0,0,HelperSwitchGap,-HeaderLineGap);Panel.SetZIndex(helper,10);headerTrail!.Children.Insert(0,helper);
    }
    // Bottom of the figure's line, of the status line and of the summary status (window coordinates), for the layout check.
    internal (double Figure,double Status,double Summary) FooterBottoms(){
        double Bottom(FrameworkElement e)=>e.IsVisible?e.TranslatePoint(new Point(0,e.ActualHeight),this).Y:double.NaN;
        return(Bottom((FrameworkElement)helperButton.Content),Bottom(status),summaryPane.StateBottom(this));
    }
    internal void AlignHelper(){
        if(SheetLayout||ReferenceEquals(helperButton?.Parent,headerTrail))return;
        if(helperButton?.Content is not HelperBot||helperButton.Parent is not FrameworkElement row||versionButton is not {} anchor||!anchor.IsVisible||!row.IsVisible||anchor.ActualWidth<=0)return;
        try{
            double anchorRight=anchor.TranslatePoint(new Point(anchor.ActualWidth,0),row).X;double right=Math.Max(0,row.ActualWidth-anchorRight);
            if(Math.Abs(helperButton.Margin.Right-right)>.5)helperButton.Margin=new Thickness(helperButton.Margin.Left,helperButton.Margin.Top,right,helperButton.Margin.Bottom);
        }catch(InvalidOperationException){}
    }
    // 0.12.9.17: the figure stands in the header, so the panel opens right below it, its right edge level with the figure's (0.12.9.18,
    // the figure now stands at the right); as high as the room
    // below allows (at most 540 px). Before, it opened above the figure on the transcript frame.
    void PlaceHelp(){
        if(helpPanel==null||helpPanel.Visibility!=Visibility.Visible||!helperButton.IsVisible)return;
        try{
            // Sheet: the figure stands in the sidebar, the panel opens beside it, its lower edge level with the line the figure walks on.
            if(SheetLayout){
                double ground=sidebarLine!.TranslatePoint(new Point(),helpLayer).Y;helpPanel.Width=Math.Max(260,Math.Min(400,helpLayer.ActualWidth-16));helpPanel.Height=Math.Max(240,Math.Min(540,ground-8));
                helpPanel.Margin=new Thickness(Math.Max(8,Math.Min(SidebarWidth+8,helpLayer.ActualWidth-helpPanel.Width-8)),Math.Max(8,ground-helpPanel.Height),0,0);return;
            }
            var at=helperButton.TranslatePoint(new Point(),helpLayer);double top=Math.Max(8,at.Y+helperButton.ActualHeight+6);
            helpPanel.Width=Math.Max(260,Math.Min(400,helpLayer.ActualWidth-16));helpPanel.Height=Math.Max(240,Math.Min(540,helpLayer.ActualHeight-top-8));
            double left=Math.Max(8,Math.Min(at.X+helperButton.ActualWidth-helpPanel.Width,helpLayer.ActualWidth-helpPanel.Width-8));
            helpPanel.Margin=new Thickness(left,Math.Min(top,Math.Max(8,helpLayer.ActualHeight-helpPanel.Height-8)),0,0);
        }catch(InvalidOperationException){}
    }
}
