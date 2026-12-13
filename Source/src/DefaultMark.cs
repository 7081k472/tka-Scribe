using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
namespace TkaScribe;

// The default of a list is marked in the list and in the closed box with "(default)". Only the display changes: the items, the selection values and the saved
// settings stay as they are. Items whose text already says "default" are left alone.
internal static class DefaultMark
{
    internal const string Word="default";
    internal static string Label(string text,bool isDefault)=>isDefault&&!text.Contains(Word,StringComparison.OrdinalIgnoreCase)?text+" (default)":text;
    sealed class Converter(Func<object?,bool> isDefault):IValueConverter
    {
        public object Convert(object? value,Type targetType,object? parameter,CultureInfo culture)=>Label(value?.ToString()??"",isDefault(value));
        public object ConvertBack(object? value,Type targetType,object? parameter,CultureInfo culture)=>throw new NotSupportedException();
    }
    internal static void Apply(ComboBox box,Func<object?,bool> isDefault){
        var text=new FrameworkElementFactory(typeof(TextBlock));text.SetBinding(TextBlock.TextProperty,new Binding{Converter=new Converter(isDefault)});text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
        box.ItemTemplate=new DataTemplate{VisualTree=text};
    }
    // The item at this position is the default (items are read when the list is built).
    internal static void Index(ComboBox box,int index){object? item=index>=0&&index<box.Items.Count?box.Items[index]:null;if(item!=null)Apply(box,x=>Equals(x,item));}
}