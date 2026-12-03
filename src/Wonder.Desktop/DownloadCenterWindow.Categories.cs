// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Controls;
using Wonder.Core;
using ResourceProvider = Wonder.Core.ResourceProvider;

namespace Wonder.Desktop;

internal sealed partial class DownloadCenterWindow
{
    private readonly ComboBox _category = Choice("内容分类");
    private readonly TextBlock _categoryNotice = PageStyles.Hint();
    private (ResourceProvider, DownloadResourceKind)? _categoryContext;
    private CancellationTokenSource? _categoryRequest;
    private IReadOnlyList<ResourceCategory> _categories = [];
    private bool _changingCategories;
    private string? SelectedCategoryId => _category.SelectedIndex > 0 && _category.SelectedIndex <= _categories.Count
        ? _categories[_category.SelectedIndex - 1].Id : null;

    private Control BuildCategoryField()
    {
        _categoryNotice.IsVisible = false;
        _category.SelectionChanged += (_, _) =>
        {
            if (!_changingCategories && IsResourcePage) UiOperation.Start(() => SearchResourcesAsync(0), () => _closed);
        };
        var field = Field("内容分类", _category);
        field.Children.Add(_categoryNotice);
        return field;
    }

    private void EnsureResourceCategories(ResourceProvider provider, DownloadResourceKind kind)
    {
        if (_categoryContext == (provider, kind)) return;
        _categoryRequest?.Cancel();
        _categoryContext = (provider, kind);
        SetCategories([]);
        _categoryNotice.IsVisible = false;
        var request = _categoryRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        UiOperation.Start(LoadAsync, () => _closed);
        async Task LoadAsync()
        {
            try
            {
                var categories = await _downloads.Catalog.GetResourceCategoriesAsync(provider, kind, _downloads.Options, request.Token);
                if (!_closed && !request.IsCancellationRequested) SetCategories(categories);
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (_closed || request.IsCancellationRequested) return;
                _categoryContext = null;
                _categoryNotice.Text = "分类读取失败，重新搜索可重试。";
                ToolTip.SetTip(_categoryNotice, error.Message);
                _categoryNotice.IsVisible = true;
            }
            finally
            {
                if (ReferenceEquals(_categoryRequest, request)) _categoryRequest = null;
                request.Dispose();
            }
        }
    }

    private void SetCategories(IReadOnlyList<ResourceCategory> categories)
    {
        _changingCategories = true;
        try
        {
            _categories = categories;
            _category.ItemsSource = new[] { "全部分类" }.Concat(categories.Select(category => category.Name)).ToArray();
            _category.SelectedIndex = 0;
            _category.IsEnabled = categories.Count > 0;
        }
        finally { _changingCategories = false; }
    }
}
