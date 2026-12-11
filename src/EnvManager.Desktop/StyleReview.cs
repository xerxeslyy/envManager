using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EnvManager.Core;

namespace EnvManager.Desktop;

internal static class StyleReview
{
    private static IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is not Visual)return [];
        var result=new List<T>();
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);if(child is T match)result.Add(match);result.AddRange(Children<T>(child));}
        return result;
    }
    private static bool InGrid(DependencyObject element)
    {for(var parent=VisualTreeHelper.GetParent(element);parent!=null;parent=VisualTreeHelper.GetParent(parent))if(parent is DataGrid)return true;return false;}
    public static object Verify(Window window)
    {
        window.UpdateLayout();var errors=new List<string>();var root=(FrameworkElement)window.Content;
        var buttons=Children<Button>(root).Where(b=>b.IsVisible&&b.ActualHeight>0).ToList();
        foreach(var button in buttons)
        {
            var expected=InGrid(button)?30:36;
            if(Math.Abs(button.ActualHeight-expected)>0.6)errors.Add("按钮高度："+button.Content+" = "+button.ActualHeight);
            if(Math.Abs(button.FontSize-(InGrid(button)?12:13))>0.1)errors.Add("按钮字号："+button.Content);
            if(!InGrid(button)){var p=button.TranslatePoint(new Point(),root);if(p.X< -1||p.X+button.ActualWidth>root.ActualWidth+1)errors.Add("按钮超出窗口："+button.Content);}
        }
        var icons=Children<Viewbox>(root).Where(v=>v.Name=="Glyph"&&v.IsVisible).ToList();
        foreach(var icon in icons)if(Math.Abs(icon.ActualWidth-16)>0.1||Math.Abs(icon.ActualHeight-16)>0.1)errors.Add("图标尺寸不统一");
        foreach(var combo in Children<ComboBox>(root).Where(x=>x.IsVisible))if(Math.Abs(combo.ActualHeight-36)>0.6)errors.Add("选择器高度不统一："+combo.Name);
        foreach(var search in Children<TextBox>(root).Where(x=>x.Name is "Search" or "SearchBox"))if(Math.Abs(search.ActualHeight-36)>0.6)errors.Add("搜索框高度不统一");
        var cellCount=0;
        foreach(var cell in Children<DataGridCell>(root).Where(x=>x.IsVisible&&x.ActualHeight>0))
        {
            if(cell.Column is not DataGridTextColumn)continue;
            var text=Children<TextBlock>(cell).FirstOrDefault(x=>x.ActualHeight>0);if(text==null)continue;cellCount++;
            var y=text.TranslatePoint(new Point(),cell).Y;var center=(cell.ActualHeight-text.ActualHeight)/2;
            if(Math.Abs(y-center)>1.5)errors.Add("单元格未垂直居中："+text.Text);
            var column=(DataGridTextColumn)cell.Column;
            if(column.ElementStyle==window.FindResource("CellCenter")||column.ElementStyle==window.FindResource("CellStatus"))if(text.TextAlignment!=TextAlignment.Center)errors.Add("短字段未水平居中："+text.Text);
        }
        if(!window.Title.Contains(Product.Name))errors.Add("窗口品牌名称错误");
        if(cellCount==0)errors.Add("没有实际渲染的单元格可验证");
        if(errors.Count>0)throw new InvalidOperationException(string.Join("\n",errors.Distinct()));
        return new{result="PASS",buttons=buttons.Count,icons=icons.Count,cells=cellCount,checks=new[]{"品牌名称","按钮和搜索框高度","按钮字号","图标尺寸","单元格垂直居中","版本状态水平居中","工具栏不超出窗口"}};
    }
}
