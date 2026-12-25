using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Editor which can take several lines. Its caption and button are placed near the first one.
/// </summary>
internal interface IMultilineEditor
{
    /// <summary>
    /// Height of the first line. It is known after measuring.
    /// </summary>
    double FirstLineHeight { get; }
}

/// <summary>
/// Places a caption, an editor and a button in a line. In a narrow place the editor takes the next line.
/// </summary>
/// <remarks>
/// The same editors are used in the wide tree and in the narrow panel of the tiles view.
/// </remarks>
internal class FieldPanel : Panel
{
    /// <summary>
    /// When there is less space, the editor is placed under the caption.
    /// </summary>
    private const double MinLineWidth = 440;

    /// <summary>
    /// Shift of the editor placed under the caption: borders of fields are aligned with texts.
    /// </summary>
    private const double ColumnIndent = 3;

    private Control? _caption;
    private Control? _editor;
    private Control? _button;

    /// <summary>
    /// Is the editor placed under the caption. The place can be a bit narrower than the measured one, so the choice is made only once.
    /// </summary>
    private bool _isColumn;

    /// <summary>
    /// Width of the caption in a line. By default the caption takes the place it needs.
    /// </summary>
    protected double CaptionWidth { get; init; }

    /// <summary>
    /// Is the editor placed under the caption. By default it depends on the free space.
    /// </summary>
    protected bool? IsColumn { get; init; }

    /// <summary>
    /// The button belongs to the editor and is placed right after it. By default it is placed at the right edge.
    /// </summary>
    protected bool HasCloseButton { get; init; }

    /// <summary>
    /// Places controls. The caption and the button are optional.
    /// </summary>
    public void SetContent(Control? caption, Control editor, Control? button)
    {
        (_caption, _editor, _button) = (caption, editor, button);
        Children.Clear();

        foreach (var control in new[] { caption, editor, button })
        {
            if (control != null)
            {
                Children.Add(control);
            }
        }
    }

    private double GetCaptionWidth() => _caption == null ? 0 : Math.Max(CaptionWidth, _caption.DesiredSize.Width);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_editor == null)
        {
            return default;
        }

        _isColumn = _caption != null && (IsColumn ?? availableSize.Width < MinLineWidth);
        _button?.Measure(availableSize);
        var button = _button?.DesiredSize ?? default;

        _caption?.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - button.Width)));
        var caption = new Size(GetCaptionWidth(), _caption?.DesiredSize.Height ?? 0);

        if (_isColumn)
        {
            var indent = IsColumn == true ? 0 : ColumnIndent;
            _editor.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - indent)));

            return new Size(
                Math.Max(caption.Width + button.Width, indent + _editor.DesiredSize.Width),
                Math.Max(caption.Height, button.Height) + _editor.DesiredSize.Height);
        }

        _editor.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - caption.Width - button.Width)));

        return new Size(
            caption.Width + _editor.DesiredSize.Width + button.Width,
            Math.Max(_editor.DesiredSize.Height, Math.Max(caption.Height, button.Height)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_editor == null)
        {
            return finalSize;
        }

        var button = _button?.DesiredSize ?? default;
        var caption = new Size(Math.Min(GetCaptionWidth(), Math.Max(0, finalSize.Width - button.Width)), _caption?.DesiredSize.Height ?? 0);

        if (_isColumn)
        {
            // A button of a wide editor belongs to its caption, other ones make a column at the right edge
            var titleHeight = Math.Max(caption.Height, button.Height);
            var indent = IsColumn == true ? 0 : ColumnIndent;

            _caption!.Arrange(new Rect(0, 0, caption.Width, titleHeight));
            _button?.Arrange(new Rect(IsColumn == true ? caption.Width : finalSize.Width - button.Width, 0, button.Width, titleHeight));
            _editor.Arrange(new Rect(indent, titleHeight, Math.Max(0, finalSize.Width - indent), Math.Max(0, finalSize.Height - titleHeight)));
            return finalSize;
        }

        var editorWidth = Math.Max(0, finalSize.Width - caption.Width - button.Width);
        editorWidth = HasCloseButton ? Math.Min(editorWidth, _editor.DesiredSize.Width) : editorWidth;

        var lineHeight = _editor is IMultilineEditor editor
            ? Math.Max(editor.FirstLineHeight, Math.Max(caption.Height, button.Height))
            : finalSize.Height;

        _caption?.Arrange(new Rect(0, 0, caption.Width, lineHeight));
        _editor.Arrange(new Rect(caption.Width, 0, editorWidth, finalSize.Height));
        _button?.Arrange(new Rect(HasCloseButton ? caption.Width + editorWidth : finalSize.Width - button.Width, 0, button.Width, lineHeight));
        return finalSize;
    }
}
