using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DiskUsage.App.Controls;
using DiskUsage.App.ViewModels;

namespace DiskUsage.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }

    /// <summary>오른쪽 클릭한 항목을 먼저 선택해 컨텍스트 메뉴가 그 항목을 대상으로 동작하게 한다.</summary>
    private static void SelectItemUnderMouse<T>(object sender, MouseButtonEventArgs e)
        where T : DependencyObject
    {
        if (e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        DependencyObject? current = source;
        while (current is not null && current is not T)
        {
            // TextBlock 안의 Run 처럼 시각 트리에 없는 요소는 논리 부모를 따라 올라간다.
            current = current switch
            {
                Visual or Visual3D => VisualTreeHelper.GetParent(current),
                FrameworkContentElement element => element.Parent,
                _ => null,
            };
        }

        switch (current)
        {
            case TreeViewItem treeItem:
                treeItem.IsSelected = true;
                break;
            case ListViewItem listItem:
                listItem.IsSelected = true;
                break;
        }
    }

    private void OnTreeViewPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        SelectItemUnderMouse<TreeViewItem>(sender, e);
    }

    private void OnListViewPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        SelectItemUnderMouse<ListViewItem>(sender, e);
    }

    private void OnListViewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListView { SelectedItem: { } selected })
        {
            _viewModel.OpenInExplorerCommand.Execute(selected);
        }
    }

    /// <summary>파이 조각을 클릭하면 그 폴더 안으로 들어간다.</summary>
    private void OnSliceClicked(object sender, PieChartSliceEventArgs e)
    {
        _viewModel.DrillInto(e.Item);
    }

    /// <summary>범례를 더블클릭해도 조각을 클릭한 것과 같게 동작한다.</summary>
    private void OnLegendMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListView { SelectedItem: { } selected })
        {
            _viewModel.DrillInto(selected);
        }
    }
}
