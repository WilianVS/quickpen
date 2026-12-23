using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace QuickPen
{
    public enum ToolMode
    {
        Cursor,
        Pen,
        Highlighter,
        Arrow,
        Line,
        Rect,
        Ellipse,
        Text,
        Eraser
    }

    public enum BoardMode
    {
        Transparent,
        DarkBoard,
        WhiteBoard
    }

    public enum UiStyle
    {
        Ios,
        Classic
    }

    internal enum ActionType
    {
        Add,
        Remove,
        Clear
    }

    internal class HistoryAction
    {
        public ActionType Type;
        public UIElement Element;
        public int Index;
        public List<UIElement> Snapshot;
    }

    internal static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        public const int WM_HOTKEY = 0x0312;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint WDA_NONE = 0x00000000;
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
    }

    public class AppController
    {
        public OverlayWindow Overlay;
        public ToolbarWindow Toolbar;

        private ToolMode _currentTool = ToolMode.Cursor;
        private ToolMode _lastDrawTool = ToolMode.Pen;
        private Color _currentColor = Color.FromRgb(0xFF, 0x3B, 0x30);
        private double _brushSize = 6.0;
        private BoardMode _boardMode = BoardMode.Transparent;
        private bool _inkVisible = true;
        private bool _obsStealth = false;
        private UiStyle _uiStyle = UiStyle.Ios;

        private readonly Stack<HistoryAction> _undoStack = new Stack<HistoryAction>();
        private readonly Stack<HistoryAction> _redoStack = new Stack<HistoryAction>();

        public ToolMode CurrentTool { get { return _currentTool; } }
        public Color CurrentColor { get { return _currentColor; } }
        public double BrushSize { get { return _brushSize; } }
        public BoardMode CurrentBoardMode { get { return _boardMode; } }
        public bool InkVisible { get { return _inkVisible; } }
        public bool ObsStealth { get { return _obsStealth; } }
        public UiStyle CurrentUiStyle { get { return _uiStyle; } }

        private static string GetPrefsPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return System.IO.Path.Combine(appData, "QuickPen", "theme.txt");
        }

        private void LoadStylePreference()
        {
            try
            {
                string path = GetPrefsPath();
                if (File.Exists(path))
                {
                    string val = File.ReadAllText(path).Trim();
                    if (string.Equals(val, "Classic", StringComparison.OrdinalIgnoreCase))
                    {
                        _uiStyle = UiStyle.Classic;
                    }
                    else
                    {
                        _uiStyle = UiStyle.Ios;
                    }
                }
            }
            catch
            {
                _uiStyle = UiStyle.Ios;
            }
        }

        private void SaveStylePreference()
        {
            try
            {
                string path = GetPrefsPath();
                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(path, _uiStyle == UiStyle.Classic ? "Classic" : "Ios");
            }
            catch
            {
            }
        }

        public void Initialize()
        {
            LoadStylePreference();

            Overlay = new OverlayWindow(this);
            Toolbar = new ToolbarWindow(this);

            Overlay.Show();
            Toolbar.Show();

            SetTool(ToolMode.Cursor);
            ApplyBoardMode();
            Toolbar.RefreshUI();
        }

        public void ToggleUiStyle()
        {
            _uiStyle = (_uiStyle == UiStyle.Ios) ? UiStyle.Classic : UiStyle.Ios;
            SaveStylePreference();
            if (Toolbar != null)
            {
                Toolbar.RebuildForStyle();
                Toolbar.RefreshUI();
            }
        }

        public void SetTool(ToolMode tool)
        {
            if (Overlay != null)
            {
                Overlay.CancelActiveInput();
            }
            if (tool != ToolMode.Cursor)
            {
                _lastDrawTool = tool;
            }
            _currentTool = tool;
            if (Overlay != null)
            {
                Overlay.ApplyToolState(tool);
            }
            if (Toolbar != null)
            {
                Toolbar.RefreshUI();
            }
        }

        public void ToggleDrawMode()
        {
            if (_currentTool == ToolMode.Cursor)
            {
                SetTool(_lastDrawTool == ToolMode.Cursor ? ToolMode.Pen : _lastDrawTool);
            }
            else
            {
                SetTool(ToolMode.Cursor);
            }
        }

        public void SetColor(Color color)
        {
            _currentColor = color;
            if (_currentTool == ToolMode.Cursor || _currentTool == ToolMode.Eraser)
            {
                SetTool(_lastDrawTool == ToolMode.Eraser ? ToolMode.Pen : _lastDrawTool);
            }
            if (Toolbar != null)
            {
                Toolbar.RefreshUI();
            }
        }

        public void SetBrushSize(double size)
        {
            if (size < 2.0) size = 2.0;
            if (size > 28.0) size = 28.0;
            _brushSize = size;
            if (Toolbar != null)
            {
                Toolbar.RefreshUI();
            }
        }

        public void CycleBoardMode()
        {
            if (_boardMode == BoardMode.Transparent)
            {
                _boardMode = BoardMode.DarkBoard;
            }
            else if (_boardMode == BoardMode.DarkBoard)
            {
                _boardMode = BoardMode.WhiteBoard;
            }
            else
            {
                _boardMode = BoardMode.Transparent;
            }
            ApplyBoardMode();
            if (Toolbar != null)
            {
                Toolbar.RefreshUI();
            }
        }

        private void ApplyBoardMode()
        {
            if (Overlay != null)
            {
                Overlay.ApplyBoardMode(_boardMode);
            }
        }

        public void ToggleInkVisible()
        {
            _inkVisible = !_inkVisible;
            if (Overlay != null)
            {
                Overlay.SetInkVisibility(_inkVisible);
            }
            if (Toolbar != null)
            {
                Toolbar.RefreshUI();
            }
        }

        public void ToggleObsStealth()
        {
            _obsStealth = !_obsStealth;
            if (Toolbar != null)
            {
                Toolbar.ApplyObsStealth(_obsStealth);
                Toolbar.RefreshUI();
            }
        }

        public void RecordAdd(UIElement element)
        {
            HistoryAction action = new HistoryAction();
            action.Type = ActionType.Add;
            action.Element = element;
            action.Index = Overlay.InkCanvas.Children.IndexOf(element);
            _undoStack.Push(action);
            _redoStack.Clear();
            if (!_inkVisible)
            {
                _inkVisible = true;
                Overlay.SetInkVisibility(true);
            }
            Toolbar.RefreshUI();
        }

        public void RecordRemove(UIElement element, int index)
        {
            HistoryAction action = new HistoryAction();
            action.Type = ActionType.Remove;
            action.Element = element;
            action.Index = index;
            _undoStack.Push(action);
            _redoStack.Clear();
            Toolbar.RefreshUI();
        }

        public void ClearAll()
        {
            if (Overlay == null) return;
            Overlay.CancelActiveInput();
            if (Overlay.InkCanvas.Children.Count == 0) return;

            List<UIElement> snapshot = new List<UIElement>();
            foreach (UIElement child in Overlay.InkCanvas.Children)
            {
                snapshot.Add(child);
            }
            Overlay.InkCanvas.Children.Clear();

            HistoryAction action = new HistoryAction();
            action.Type = ActionType.Clear;
            action.Snapshot = snapshot;
            _undoStack.Push(action);
            _redoStack.Clear();
            Toolbar.RefreshUI();
        }

        public void Undo()
        {
            if (Overlay == null) return;
            Overlay.CancelActiveInput();
            if (_undoStack.Count == 0) return;

            HistoryAction action = _undoStack.Pop();
            if (action.Type == ActionType.Add)
            {
                Overlay.InkCanvas.Children.Remove(action.Element);
            }
            else if (action.Type == ActionType.Remove)
            {
                int idx = action.Index;
                if (idx < 0 || idx > Overlay.InkCanvas.Children.Count)
                {
                    idx = Overlay.InkCanvas.Children.Count;
                }
                Overlay.InkCanvas.Children.Insert(idx, action.Element);
            }
            else if (action.Type == ActionType.Clear)
            {
                Overlay.InkCanvas.Children.Clear();
                foreach (UIElement el in action.Snapshot)
                {
                    Overlay.InkCanvas.Children.Add(el);
                }
            }
            _redoStack.Push(action);
            Toolbar.RefreshUI();
        }

        public void Redo()
        {
            if (Overlay == null) return;
            Overlay.CancelActiveInput();
            if (_redoStack.Count == 0) return;

            HistoryAction action = _redoStack.Pop();
            if (action.Type == ActionType.Add)
            {
                int idx = action.Index;
                if (idx < 0 || idx > Overlay.InkCanvas.Children.Count)
                {
                    idx = Overlay.InkCanvas.Children.Count;
                }
                Overlay.InkCanvas.Children.Insert(idx, action.Element);
            }
            else if (action.Type == ActionType.Remove)
            {
                Overlay.InkCanvas.Children.Remove(action.Element);
            }
            else if (action.Type == ActionType.Clear)
            {
                Overlay.InkCanvas.Children.Clear();
            }
            _undoStack.Push(action);
            Toolbar.RefreshUI();
        }

        public bool CanUndo { get { return _undoStack.Count > 0; } }
        public bool CanRedo { get { return _redoStack.Count > 0; } }

        public void Shutdown()
        {
            if (Toolbar != null)
            {
                Toolbar.UnregisterHotKeys();
            }
            Application.Current.Shutdown();
        }
    }

    public class OverlayWindow : Window
    {
        private readonly AppController _controller;
        private readonly Grid _rootGrid;
        public readonly Canvas InkCanvas;
        private readonly Canvas _uiCanvas;

        private IntPtr _hwnd = IntPtr.Zero;
        private bool _isDrawing = false;
        private bool _isErasing = false;
        private Point _startPoint;
        private Point _lastPoint;

        private Polyline _activePolyline;
        private Line _activeLine;
        private Rectangle _activeRect;
        private Ellipse _activeEllipse;
        private Grid _activeArrow;
        private Line _activeArrowLine;
        private Polygon _activeArrowHead;
        private Border _activeTextHost;
        private TextBox _activeTextBox;
        private Point _activeTextPos;

        public OverlayWindow(AppController controller)
        {
            _controller = controller;

            Title = "QuickPen Overlay";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent;

            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            _rootGrid = new Grid();
            _rootGrid.Background = Brushes.Transparent;

            InkCanvas = new Canvas();
            InkCanvas.Background = null;
            InkCanvas.IsHitTestVisible = true;
            RenderOptions.SetEdgeMode(InkCanvas, EdgeMode.Unspecified);

            _uiCanvas = new Canvas();
            _uiCanvas.Background = null;

            _rootGrid.Children.Add(InkCanvas);
            _rootGrid.Children.Add(_uiCanvas);

            Content = _rootGrid;

            SourceInitialized += OnSourceInitialized;
            MouseLeftButtonDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
            MouseWheel += OnMouseWheel;
            KeyDown += OnKeyDown;
            LostMouseCapture += OnLostMouseCapture;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hwnd = helper.Handle;
            ApplyToolState(_controller.CurrentTool);
        }

        private void SetClickThrough(bool clickThrough)
        {
            if (_hwnd == IntPtr.Zero) return;
            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            if (clickThrough)
            {
                exStyle |= NativeMethods.WS_EX_TRANSPARENT;
            }
            else
            {
                exStyle &= ~NativeMethods.WS_EX_TRANSPARENT;
            }
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
        }

        public void ApplyToolState(ToolMode tool)
        {
            bool isCursor = (tool == ToolMode.Cursor);
            SetClickThrough(isCursor);
            UpdateBackgroundBrush();

            if (isCursor)
            {
                Cursor = Cursors.Arrow;
            }
            else if (tool == ToolMode.Text)
            {
                Cursor = Cursors.IBeam;
            }
            else if (tool == ToolMode.Eraser)
            {
                Cursor = Cursors.No;
            }
            else
            {
                Cursor = Cursors.Cross;
            }

            if (!isCursor && IsVisible)
            {
                Topmost = true;
            }
        }

        public void ApplyBoardMode(BoardMode mode)
        {
            UpdateBackgroundBrush();
        }

        private void UpdateBackgroundBrush()
        {
            BoardMode board = _controller.CurrentBoardMode;
            bool isCursor = (_controller.CurrentTool == ToolMode.Cursor);

            if (board == BoardMode.DarkBoard)
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x14, 0x16, 0x1D));
            }
            else if (board == BoardMode.WhiteBoard)
            {
                Background = new SolidColorBrush(Color.FromArgb(0xF2, 0xFA, 0xFA, 0xFA));
            }
            else
            {
                if (isCursor)
                {
                    Background = Brushes.Transparent;
                }
                else
                {
                    Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
                }
            }
        }

        public void SetInkVisibility(bool visible)
        {
            InkCanvas.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private SolidColorBrush GetStrokeBrush(bool highlighter)
        {
            Color c = _controller.CurrentColor;
            if (highlighter)
            {
                SolidColorBrush hb = new SolidColorBrush(Color.FromArgb(110, c.R, c.G, c.B));
                hb.Freeze();
                return hb;
            }
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (_activeTextBox != null)
            {
                return;
            }
            if (e.Key == Key.Escape)
            {
                _controller.SetTool(ToolMode.Cursor);
                e.Handled = true;
            }
            else if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (e.Key == Key.Z)
                {
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                    {
                        _controller.Redo();
                    }
                    else
                    {
                        _controller.Undo();
                    }
                    e.Handled = true;
                }
                else if (e.Key == Key.Y)
                {
                    _controller.Redo();
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Delete)
            {
                _controller.ClearAll();
                e.Handled = true;
            }
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_controller.CurrentTool == ToolMode.Cursor) return;
            double delta = e.Delta > 0 ? 1.5 : -1.5;
            _controller.SetBrushSize(_controller.BrushSize + delta);
            e.Handled = true;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            ToolMode tool = _controller.CurrentTool;
            if (tool == ToolMode.Cursor) return;

            Point pos = e.GetPosition(InkCanvas);

            if (tool == ToolMode.Text)
            {
                if (_activeTextHost != null)
                {
                    CommitActiveText();
                }
                BeginTextInput(pos);
                e.Handled = true;
                return;
            }

            if (tool == ToolMode.Eraser)
            {
                _isErasing = true;
                CaptureMouse();
                EraseAt(pos);
                e.Handled = true;
                return;
            }

            if (!_controller.InkVisible)
            {
                _controller.ToggleInkVisible();
            }

            _startPoint = pos;
            _lastPoint = pos;
            _isDrawing = true;
            CaptureMouse();

            double size = _controller.BrushSize;

            if (tool == ToolMode.Pen || tool == ToolMode.Highlighter)
            {
                bool isHi = (tool == ToolMode.Highlighter);
                Polyline pl = new Polyline();
                pl.Stroke = GetStrokeBrush(isHi);
                pl.StrokeThickness = isHi ? size * 3.2 : size;
                pl.StrokeLineJoin = PenLineJoin.Round;
                pl.StrokeStartLineCap = PenLineCap.Round;
                pl.StrokeEndLineCap = PenLineCap.Round;
                pl.Points.Add(pos);
                pl.Points.Add(new Point(pos.X + 0.1, pos.Y + 0.1));
                _activePolyline = pl;
                InkCanvas.Children.Add(pl);
            }
            else if (tool == ToolMode.Line)
            {
                Line line = new Line();
                line.Stroke = GetStrokeBrush(false);
                line.StrokeThickness = size;
                line.StrokeStartLineCap = PenLineCap.Round;
                line.StrokeEndLineCap = PenLineCap.Round;
                line.X1 = pos.X;
                line.Y1 = pos.Y;
                line.X2 = pos.X;
                line.Y2 = pos.Y;
                _activeLine = line;
                InkCanvas.Children.Add(line);
            }
            else if (tool == ToolMode.Arrow)
            {
                Grid g = new Grid();
                g.IsHitTestVisible = true;
                Canvas.SetLeft(g, 0);
                Canvas.SetTop(g, 0);
                g.Width = InkCanvas.ActualWidth > 0 ? InkCanvas.ActualWidth : Width;
                g.Height = InkCanvas.ActualHeight > 0 ? InkCanvas.ActualHeight : Height;

                SolidColorBrush brush = GetStrokeBrush(false);

                Line shaft = new Line();
                shaft.Stroke = brush;
                shaft.StrokeThickness = size;
                shaft.StrokeStartLineCap = PenLineCap.Round;
                shaft.StrokeEndLineCap = PenLineCap.Flat;
                shaft.X1 = pos.X;
                shaft.Y1 = pos.Y;
                shaft.X2 = pos.X;
                shaft.Y2 = pos.Y;

                Polygon head = new Polygon();
                head.Fill = brush;

                g.Children.Add(shaft);
                g.Children.Add(head);

                _activeArrow = g;
                _activeArrowLine = shaft;
                _activeArrowHead = head;
                InkCanvas.Children.Add(g);
            }
            else if (tool == ToolMode.Rect)
            {
                Rectangle r = new Rectangle();
                r.Stroke = GetStrokeBrush(false);
                r.StrokeThickness = size;
                r.RadiusX = 6;
                r.RadiusY = 6;
                r.Width = 0;
                r.Height = 0;
                Canvas.SetLeft(r, pos.X);
                Canvas.SetTop(r, pos.Y);
                _activeRect = r;
                InkCanvas.Children.Add(r);
            }
            else if (tool == ToolMode.Ellipse)
            {
                Ellipse el = new Ellipse();
                el.Stroke = GetStrokeBrush(false);
                el.StrokeThickness = size;
                el.Width = 0;
                el.Height = 0;
                Canvas.SetLeft(el, pos.X);
                Canvas.SetTop(el, pos.Y);
                _activeEllipse = el;
                InkCanvas.Children.Add(el);
            }

            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            Point pos = e.GetPosition(InkCanvas);

            if (_isErasing)
            {
                EraseAt(pos);
                e.Handled = true;
                return;
            }

            if (!_isDrawing) return;

            ToolMode tool = _controller.CurrentTool;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            if (tool == ToolMode.Pen || tool == ToolMode.Highlighter)
            {
                if (_activePolyline != null)
                {
                    double dx = pos.X - _lastPoint.X;
                    double dy = pos.Y - _lastPoint.Y;
                    if ((dx * dx + dy * dy) >= 2.25)
                    {
                        _activePolyline.Points.Add(pos);
                        _lastPoint = pos;
                    }
                }
            }
            else if (tool == ToolMode.Line && _activeLine != null)
            {
                Point target = shift ? SnapAngle(_startPoint, pos) : pos;
                _activeLine.X2 = target.X;
                _activeLine.Y2 = target.Y;
            }
            else if (tool == ToolMode.Arrow && _activeArrow != null)
            {
                Point target = shift ? SnapAngle(_startPoint, pos) : pos;
                UpdateArrowGeometry(_startPoint, target, _controller.BrushSize);
            }
            else if (tool == ToolMode.Rect && _activeRect != null)
            {
                Rect bounds = ComputeShapeBounds(_startPoint, pos, shift);
                Canvas.SetLeft(_activeRect, bounds.X);
                Canvas.SetTop(_activeRect, bounds.Y);
                _activeRect.Width = bounds.Width;
                _activeRect.Height = bounds.Height;
            }
            else if (tool == ToolMode.Ellipse && _activeEllipse != null)
            {
                Rect bounds = ComputeShapeBounds(_startPoint, pos, shift);
                Canvas.SetLeft(_activeEllipse, bounds.X);
                Canvas.SetTop(_activeEllipse, bounds.Y);
                _activeEllipse.Width = bounds.Width;
                _activeEllipse.Height = bounds.Height;
            }

            e.Handled = true;
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isErasing)
            {
                _isErasing = false;
                ReleaseMouseCapture();
                e.Handled = true;
                return;
            }

            if (!_isDrawing) return;
            _isDrawing = false;
            ReleaseMouseCapture();

            UIElement committed = null;
            if (_activePolyline != null)
            {
                committed = _activePolyline;
                _activePolyline = null;
            }
            else if (_activeLine != null)
            {
                double len = Distance(_startPoint, new Point(_activeLine.X2, _activeLine.Y2));
                if (len < 2.0)
                {
                    InkCanvas.Children.Remove(_activeLine);
                }
                else
                {
                    committed = _activeLine;
                }
                _activeLine = null;
            }
            else if (_activeArrow != null)
            {
                double len = Distance(_startPoint, new Point(_activeArrowLine.X2, _activeArrowLine.Y2));
                if (len < 6.0)
                {
                    InkCanvas.Children.Remove(_activeArrow);
                }
                else
                {
                    committed = _activeArrow;
                }
                _activeArrow = null;
                _activeArrowLine = null;
                _activeArrowHead = null;
            }
            else if (_activeRect != null)
            {
                if (_activeRect.Width < 2.0 && _activeRect.Height < 2.0)
                {
                    InkCanvas.Children.Remove(_activeRect);
                }
                else
                {
                    committed = _activeRect;
                }
                _activeRect = null;
            }
            else if (_activeEllipse != null)
            {
                if (_activeEllipse.Width < 2.0 && _activeEllipse.Height < 2.0)
                {
                    InkCanvas.Children.Remove(_activeEllipse);
                }
                else
                {
                    committed = _activeEllipse;
                }
                _activeEllipse = null;
            }

            if (committed != null)
            {
                _controller.RecordAdd(committed);
            }

            e.Handled = true;
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            _isErasing = false;
            if (_isDrawing)
            {
                _isDrawing = false;
                _activePolyline = null;
                _activeLine = null;
                _activeRect = null;
                _activeEllipse = null;
                _activeArrow = null;
                _activeArrowLine = null;
                _activeArrowHead = null;
            }
        }

        private void UpdateArrowGeometry(Point start, Point end, double thickness)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1.0)
            {
                _activeArrowLine.X2 = start.X;
                _activeArrowLine.Y2 = start.Y;
                _activeArrowHead.Points.Clear();
                return;
            }

            double ux = dx / len;
            double uy = dy / len;
            double headLen = Math.Max(14.0, thickness * 3.4);
            if (headLen > len * 0.65)
            {
                headLen = len * 0.65;
            }
            double headWidth = headLen * 0.62;

            Point baseCenter = new Point(end.X - ux * (headLen * 0.78), end.Y - uy * (headLen * 0.78));
            Point leftWing = new Point(end.X - ux * headLen - uy * (headWidth * 0.5), end.Y - uy * headLen + ux * (headWidth * 0.5));
            Point rightWing = new Point(end.X - ux * headLen + uy * (headWidth * 0.5), end.Y - uy * headLen - ux * (headWidth * 0.5));

            _activeArrowLine.X1 = start.X;
            _activeArrowLine.Y1 = start.Y;
            _activeArrowLine.X2 = baseCenter.X;
            _activeArrowLine.Y2 = baseCenter.Y;

            PointCollection pts = new PointCollection();
            pts.Add(end);
            pts.Add(leftWing);
            pts.Add(rightWing);
            _activeArrowHead.Points = pts;
        }

        private static Point SnapAngle(Point start, Point end)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.001) return end;
            double angle = Math.Atan2(dy, dx);
            double snap = Math.PI / 4.0;
            double snapped = Math.Round(angle / snap) * snap;
            return new Point(start.X + Math.Cos(snapped) * len, start.Y + Math.Sin(snapped) * len);
        }

        private static Rect ComputeShapeBounds(Point start, Point end, bool square)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            if (square)
            {
                double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
                dx = dx >= 0 ? side : -side;
                dy = dy >= 0 ? side : -side;
            }
            double x = dx >= 0 ? start.X : start.X + dx;
            double y = dy >= 0 ? start.Y : start.Y + dy;
            return new Rect(x, y, Math.Abs(dx), Math.Abs(dy));
        }

        private void BeginTextInput(Point pos)
        {
            _activeTextPos = pos;

            TextBox tb = new TextBox();
            tb.MinWidth = 140;
            tb.MaxWidth = 600;
            tb.FontSize = Math.Max(16.0, _controller.BrushSize * 3.0 + 6.0);
            tb.FontWeight = FontWeights.SemiBold;
            tb.FontFamily = new FontFamily("Segoe UI");
            tb.Foreground = new SolidColorBrush(_controller.CurrentColor);
            tb.CaretBrush = Brushes.White;
            tb.Background = Brushes.Transparent;
            tb.BorderThickness = new Thickness(0);
            tb.Padding = new Thickness(6, 3, 6, 3);
            tb.AcceptsReturn = false;

            Border host = new Border();
            host.Background = new SolidColorBrush(Color.FromArgb(0xDC, 0x1C, 0x1C, 0x1E));
            host.BorderBrush = new SolidColorBrush(Color.FromArgb(0xCC, 0x00, 0x7A, 0xFF));
            host.BorderThickness = new Thickness(1.5);
            host.CornerRadius = new CornerRadius(12);
            host.Padding = new Thickness(4, 2, 4, 2);
            host.Child = tb;

            Canvas.SetLeft(host, pos.X);
            Canvas.SetTop(host, pos.Y - 12);
            _uiCanvas.Children.Add(host);

            _activeTextHost = host;
            _activeTextBox = tb;

            tb.KeyDown += OnTextBoxKeyDown;
            tb.LostFocus += OnTextBoxLostFocus;

            Dispatcher.BeginInvoke(new Action(delegate()
            {
                if (_activeTextBox != null)
                {
                    Keyboard.Focus(_activeTextBox);
                    _activeTextBox.Focus();
                }
            }));
        }

        private void OnTextBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitActiveText();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelActiveInput();
                e.Handled = true;
            }
        }

        private void OnTextBoxLostFocus(object sender, RoutedEventArgs e)
        {
            CommitActiveText();
        }

        private void CommitActiveText()
        {
            if (_activeTextBox == null) return;
            TextBox tb = _activeTextBox;
            Border host = _activeTextHost;
            string text = tb.Text;
            double fontSize = tb.FontSize;
            Point pos = _activeTextPos;

            tb.KeyDown -= OnTextBoxKeyDown;
            tb.LostFocus -= OnTextBoxLostFocus;
            _uiCanvas.Children.Remove(host);
            _activeTextBox = null;
            _activeTextHost = null;

            if (string.IsNullOrWhiteSpace(text)) return;

            TextBlock block = new TextBlock();
            block.Text = text;
            block.FontSize = fontSize;
            block.FontWeight = FontWeights.SemiBold;
            block.FontFamily = new FontFamily("Segoe UI");
            block.Foreground = GetStrokeBrush(false);

            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.BlurRadius = 6;
            shadow.ShadowDepth = 1.5;
            shadow.Opacity = 0.85;
            block.Effect = shadow;

            Canvas.SetLeft(block, pos.X);
            Canvas.SetTop(block, pos.Y - 12);
            InkCanvas.Children.Add(block);
            _controller.RecordAdd(block);
        }

        public void CancelActiveInput()
        {
            if (_activeTextBox != null)
            {
                _activeTextBox.KeyDown -= OnTextBoxKeyDown;
                _activeTextBox.LostFocus -= OnTextBoxLostFocus;
                if (_activeTextHost != null)
                {
                    _uiCanvas.Children.Remove(_activeTextHost);
                }
                _activeTextBox = null;
                _activeTextHost = null;
            }
        }

        private void EraseAt(Point pos)
        {
            double radius = Math.Max(14.0, _controller.BrushSize * 1.8);
            UIElement hitElement = null;
            int hitIndex = -1;

            for (int i = InkCanvas.Children.Count - 1; i >= 0; i--)
            {
                UIElement el = InkCanvas.Children[i];
                if (IsPointNearElement(el, pos, radius))
                {
                    hitElement = el;
                    hitIndex = i;
                    break;
                }
            }

            if (hitElement != null)
            {
                InkCanvas.Children.RemoveAt(hitIndex);
                _controller.RecordRemove(hitElement, hitIndex);
            }
        }

        private static bool IsPointNearElement(UIElement el, Point p, double radius)
        {
            if (el is Polyline)
            {
                Polyline pl = (Polyline)el;
                double tol = radius + pl.StrokeThickness * 0.5;
                PointCollection pts = pl.Points;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    if (DistanceToSegment(p, pts[i], pts[i + 1]) <= tol)
                    {
                        return true;
                    }
                }
                if (pts.Count == 1 && Distance(p, pts[0]) <= tol)
                {
                    return true;
                }
                return false;
            }
            if (el is Line)
            {
                Line line = (Line)el;
                double tol = radius + line.StrokeThickness * 0.5;
                return DistanceToSegment(p, new Point(line.X1, line.Y1), new Point(line.X2, line.Y2)) <= tol;
            }
            if (el is Grid)
            {
                Grid g = (Grid)el;
                foreach (UIElement child in g.Children)
                {
                    if (child is Line)
                    {
                        Line line = (Line)child;
                        double tol = radius + line.StrokeThickness * 0.5;
                        if (DistanceToSegment(p, new Point(line.X1, line.Y1), new Point(line.X2, line.Y2)) <= tol)
                        {
                            return true;
                        }
                    }
                    else if (child is Polygon)
                    {
                        Polygon poly = (Polygon)child;
                        for (int i = 0; i < poly.Points.Count; i++)
                        {
                            Point a = poly.Points[i];
                            Point b = poly.Points[(i + 1) % poly.Points.Count];
                            if (DistanceToSegment(p, a, b) <= radius)
                            {
                                return true;
                            }
                        }
                    }
                }
                return false;
            }
            if (el is Rectangle)
            {
                Rectangle r = (Rectangle)el;
                double left = Canvas.GetLeft(r);
                double top = Canvas.GetTop(r);
                double right = left + r.Width;
                double bottom = top + r.Height;
                double tol = radius + r.StrokeThickness * 0.5;
                bool nearTop = DistanceToSegment(p, new Point(left, top), new Point(right, top)) <= tol;
                bool nearBottom = DistanceToSegment(p, new Point(left, bottom), new Point(right, bottom)) <= tol;
                bool nearLeft = DistanceToSegment(p, new Point(left, top), new Point(left, bottom)) <= tol;
                bool nearRight = DistanceToSegment(p, new Point(right, top), new Point(right, bottom)) <= tol;
                return nearTop || nearBottom || nearLeft || nearRight;
            }
            if (el is Ellipse)
            {
                Ellipse ell = (Ellipse)el;
                double rx = ell.Width * 0.5;
                double ry = ell.Height * 0.5;
                if (rx < 1.0 || ry < 1.0) return false;
                double cx = Canvas.GetLeft(ell) + rx;
                double cy = Canvas.GetTop(ell) + ry;
                double tol = radius + ell.StrokeThickness * 0.5;
                double nx = (p.X - cx) / rx;
                double ny = (p.Y - cy) / ry;
                double norm = Math.Sqrt(nx * nx + ny * ny);
                double avgR = (rx + ry) * 0.5;
                return Math.Abs(norm - 1.0) * avgR <= tol;
            }
            if (el is TextBlock)
            {
                TextBlock tb = (TextBlock)el;
                double left = Canvas.GetLeft(tb);
                double top = Canvas.GetTop(tb);
                double w = tb.ActualWidth;
                double h = tb.ActualHeight;
                Rect r = new Rect(left - 6, top - 6, w + 12, h + 12);
                return r.Contains(p);
            }
            return false;
        }

        private static double Distance(Point a, Point b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private static double DistanceToSegment(Point p, Point a, Point b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double lenSq = dx * dx + dy * dy;
            if (lenSq < 0.0001) return Distance(p, a);
            double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;
            Point proj = new Point(a.X + t * dx, a.Y + t * dy);
            return Distance(p, proj);
        }
    }

    public class ToolbarWindow : Window
    {
        private const int HK_TOGGLE_DRAW = 9001;
        private const int HK_PEN = 9002;
        private const int HK_HIGHLIGHTER = 9003;
        private const int HK_ARROW = 9004;
        private const int HK_RECT = 9005;
        private const int HK_TEXT = 9006;
        private const int HK_ERASER = 9007;
        private const int HK_UNDO = 9008;
        private const int HK_CLEAR = 9009;
        private const int HK_TOGGLE_INK = 9010;
        private const int HK_OBS_STEALTH = 9011;

        private readonly AppController _controller;
        private IntPtr _hwnd = IntPtr.Zero;
        private HwndSource _hwndSource;
        private bool _collapsed = false;
        private bool _initialPositioned = false;

        private Border _modeBadge;
        private Ellipse _modeDot;
        private TextBlock _modeBadgeText;
        private StackPanel _bodyPanel;
        private Button _collapseBtn;

        private readonly Dictionary<ToolMode, Button> _toolButtons = new Dictionary<ToolMode, Button>();
        private readonly List<KeyValuePair<Color, Border>> _colorSwatches = new List<KeyValuePair<Color, Border>>();
        private readonly List<KeyValuePair<double, Button>> _sizeButtons = new List<KeyValuePair<double, Button>>();

        private Button _undoBtn;
        private Button _redoBtn;
        private Button _eyeBtn;
        private Button _boardBtn;
        private Button _obsBtn;
        private Button _styleBtn;
        private TextBlock _sizeLabel;

        // Shared & Classic brushes
        private static readonly Brush ClassicAccentBrush = CreateBrush(0xFF, 0x3B, 0x82, 0xF6);
        private static readonly Brush ButtonIdleBrush = CreateBrush(0x00, 0x00, 0x00, 0x00);
        private static readonly Brush StealthOnBrush = CreateBrush(0xFF, 0xAF, 0x52, 0xDE);
        private static readonly Brush ClassicDrawBadgeBrush = CreateBrush(0xFF, 0x16, 0xA3, 0x4A);
        private static readonly Brush ClassicCursorBadgeBrush = CreateBrush(0xFF, 0x37, 0x41, 0x51);
        private static readonly Brush ClassicPanelBgBrush = CreateBrush(0xEE, 0x18, 0x1A, 0x22);
        private static readonly Brush ClassicPanelBorderBrush = CreateBrush(0x38, 0xFF, 0xFF, 0xFF);

        // iOS Frosted Glass brushes
        private static readonly Brush IosAccentBrush = CreateBrush(0xFF, 0x00, 0x7A, 0xFF);
        private static readonly Brush IosDrawBadgeBrush = CreateBrush(0xFF, 0x34, 0xC7, 0x59);
        private static readonly Brush IosPassBadgeBrush = CreateBrush(0x28, 0xFF, 0xFF, 0xFF);
        private static readonly Brush IosGlassBtnIdle = CreateBrush(0x1C, 0xFF, 0xFF, 0xFF);
        private static readonly Brush IosCapsuleTrack = CreateBrush(0x16, 0xFF, 0xFF, 0xFF);
        private static readonly Brush IosWarnAmber = CreateBrush(0xDD, 0xFF, 0x9F, 0x0A);

        public ToolbarWindow(AppController controller)
        {
            _controller = controller;

            Title = "QuickPen";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;

            RebuildForStyle();

            Loaded += OnLoaded;
            SourceInitialized += OnSourceInitialized;
            Closing += OnClosing;
        }

        private static SolidColorBrush CreateBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static LinearGradientBrush CreateIosGlassBackground()
        {
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0.5, 0.0);
            lg.EndPoint = new Point(0.5, 1.0);
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(0xE2, 0x2C, 0x2C, 0x30), 0.0));
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(0xDA, 0x1C, 0x1C, 0x1F), 0.45));
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(0xE0, 0x14, 0x14, 0x17), 1.0));
            lg.Freeze();
            return lg;
        }

        private static LinearGradientBrush CreateIosGlassBorder()
        {
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0.5, 0.0);
            lg.EndPoint = new Point(0.5, 1.0);
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), 0.0));
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), 0.5));
            lg.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 1.0));
            lg.Freeze();
            return lg;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_initialPositioned)
            {
                _initialPositioned = true;
                Rect work = SystemParameters.WorkArea;
                Left = work.Right - ActualWidth - 16;
                Top = work.Top + Math.Max(16, (work.Height - ActualHeight) * 0.5);
            }
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hwnd = helper.Handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }
            RegisterHotKeys();
            ApplyObsStealth(_controller.ObsStealth);
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            UnregisterHotKeys();
        }

        private void RegisterHotKeys()
        {
            if (_hwnd == IntPtr.Zero) return;
            uint mods = NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT;

            NativeMethods.RegisterHotKey(_hwnd, HK_TOGGLE_DRAW, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.D));
            NativeMethods.RegisterHotKey(_hwnd, HK_PEN, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.P));
            NativeMethods.RegisterHotKey(_hwnd, HK_HIGHLIGHTER, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.H));
            NativeMethods.RegisterHotKey(_hwnd, HK_ARROW, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.A));
            NativeMethods.RegisterHotKey(_hwnd, HK_RECT, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.R));
            NativeMethods.RegisterHotKey(_hwnd, HK_TEXT, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.T));
            NativeMethods.RegisterHotKey(_hwnd, HK_ERASER, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.E));
            NativeMethods.RegisterHotKey(_hwnd, HK_UNDO, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.Z));
            NativeMethods.RegisterHotKey(_hwnd, HK_CLEAR, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.C));
            NativeMethods.RegisterHotKey(_hwnd, HK_TOGGLE_INK, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.V));
            NativeMethods.RegisterHotKey(_hwnd, HK_OBS_STEALTH, mods, (uint)KeyInterop.VirtualKeyFromKey(Key.O));
        }

        public void UnregisterHotKeys()
        {
            if (_hwnd == IntPtr.Zero) return;
            int[] ids = new int[]
            {
                HK_TOGGLE_DRAW, HK_PEN, HK_HIGHLIGHTER, HK_ARROW, HK_RECT,
                HK_TEXT, HK_ERASER, HK_UNDO, HK_CLEAR, HK_TOGGLE_INK, HK_OBS_STEALTH
            };
            for (int i = 0; i < ids.Length; i++)
            {
                NativeMethods.UnregisterHotKey(_hwnd, ids[i]);
            }
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
        }

        public void ApplyObsStealth(bool stealth)
        {
            if (_hwnd == IntPtr.Zero) return;
            NativeMethods.SetWindowDisplayAffinity(_hwnd, stealth ? NativeMethods.WDA_EXCLUDEFROMCAPTURE : NativeMethods.WDA_NONE);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HK_TOGGLE_DRAW) { _controller.ToggleDrawMode(); handled = true; }
                else if (id == HK_PEN) { _controller.SetTool(ToolMode.Pen); handled = true; }
                else if (id == HK_HIGHLIGHTER) { _controller.SetTool(ToolMode.Highlighter); handled = true; }
                else if (id == HK_ARROW) { _controller.SetTool(ToolMode.Arrow); handled = true; }
                else if (id == HK_RECT) { _controller.SetTool(ToolMode.Rect); handled = true; }
                else if (id == HK_TEXT) { _controller.SetTool(ToolMode.Text); handled = true; }
                else if (id == HK_ERASER) { _controller.SetTool(ToolMode.Eraser); handled = true; }
                else if (id == HK_UNDO) { _controller.Undo(); handled = true; }
                else if (id == HK_CLEAR) { _controller.ClearAll(); handled = true; }
                else if (id == HK_TOGGLE_INK) { _controller.ToggleInkVisible(); handled = true; }
                else if (id == HK_OBS_STEALTH) { _controller.ToggleObsStealth(); handled = true; }
            }
            return IntPtr.Zero;
        }

        public void RebuildForStyle()
        {
            _toolButtons.Clear();
            _colorSwatches.Clear();
            _sizeButtons.Clear();
            _modeDot = null;

            if (_controller.CurrentUiStyle == UiStyle.Ios)
            {
                BuildIosUI();
            }
            else
            {
                BuildClassicUI();
            }

            if (_bodyPanel != null)
            {
                _bodyPanel.Visibility = _collapsed ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_collapseBtn != null)
            {
                _collapseBtn.Content = _collapsed ? "+" : "–";
            }
        }

        private static UIElement MakeVectorIcon(string pathData, double size, bool fill, double strokeThickness)
        {
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = Geometry.Parse(pathData);
            p.Stretch = Stretch.Uniform;
            p.Width = size;
            p.Height = size;
            p.SnapsToDevicePixels = false;
            if (fill)
            {
                p.Fill = Brushes.White;
            }
            else
            {
                p.Stroke = Brushes.White;
                p.StrokeThickness = strokeThickness;
                p.StrokeStartLineCap = PenLineCap.Round;
                p.StrokeEndLineCap = PenLineCap.Round;
                p.StrokeLineJoin = PenLineJoin.Round;
            }
            return p;
        }

        private void BuildIosUI()
        {
            Border outer = new Border();
            outer.Margin = new Thickness(14);
            outer.Background = CreateIosGlassBackground();
            outer.BorderBrush = CreateIosGlassBorder();
            outer.BorderThickness = new Thickness(1.0);
            outer.CornerRadius = new CornerRadius(24);
            outer.Padding = new Thickness(7, 8, 7, 8);

            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.BlurRadius = 26;
            shadow.ShadowDepth = 6;
            shadow.Opacity = 0.50;
            outer.Effect = shadow;

            StackPanel root = new StackPanel();
            root.Orientation = Orientation.Vertical;
            root.Width = 64;

            // iOS top grabber bar + collapse dot
            Grid header = new Grid();
            header.Cursor = Cursors.SizeAll;
            header.Background = Brushes.Transparent;
            header.Margin = new Thickness(0, 0, 0, 6);
            header.Height = 16;
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };

            Border grabber = new Border();
            grabber.Width = 26;
            grabber.Height = 3.5;
            grabber.CornerRadius = new CornerRadius(2);
            grabber.Background = CreateBrush(0x55, 0xFF, 0xFF, 0xFF);
            grabber.HorizontalAlignment = HorizontalAlignment.Center;
            grabber.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(grabber);

            _collapseBtn = new Button();
            _collapseBtn.Content = "–";
            _collapseBtn.ToolTip = "Collapse / Expand";
            _collapseBtn.Width = 16;
            _collapseBtn.Height = 16;
            _collapseBtn.FontSize = 10;
            _collapseBtn.Foreground = CreateBrush(0xCC, 0xFF, 0xFF, 0xFF);
            _collapseBtn.Background = CreateBrush(0x18, 0xFF, 0xFF, 0xFF);
            _collapseBtn.BorderThickness = new Thickness(0);
            _collapseBtn.Cursor = Cursors.Hand;
            _collapseBtn.HorizontalAlignment = HorizontalAlignment.Right;
            _collapseBtn.Template = BuildRoundedButtonTemplate(8);
            _collapseBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _collapsed = !_collapsed;
                _bodyPanel.Visibility = _collapsed ? Visibility.Collapsed : Visibility.Visible;
                _collapseBtn.Content = _collapsed ? "+" : "–";
            };
            header.Children.Add(_collapseBtn);
            root.Children.Add(header);

            // Live iOS capsule Mode pill
            _modeBadge = new Border();
            _modeBadge.CornerRadius = new CornerRadius(11);
            _modeBadge.Padding = new Thickness(6, 4, 6, 4);
            _modeBadge.Margin = new Thickness(1, 0, 1, 7);
            _modeBadge.Cursor = Cursors.Hand;
            _modeBadge.ToolTip = "Click or press Ctrl+Shift+D to toggle Draw / Click-Through";
            _modeBadge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _controller.ToggleDrawMode();
                e.Handled = true;
            };

            StackPanel modeRow = new StackPanel();
            modeRow.Orientation = Orientation.Horizontal;
            modeRow.HorizontalAlignment = HorizontalAlignment.Center;

            _modeDot = new Ellipse();
            _modeDot.Width = 6;
            _modeDot.Height = 6;
            _modeDot.VerticalAlignment = VerticalAlignment.Center;
            _modeDot.Margin = new Thickness(0, 0, 4, 0);
            modeRow.Children.Add(_modeDot);

            _modeBadgeText = new TextBlock();
            _modeBadgeText.FontSize = 9.5;
            _modeBadgeText.FontWeight = FontWeights.SemiBold;
            _modeBadgeText.FontFamily = new FontFamily("Segoe UI");
            _modeBadgeText.Foreground = Brushes.White;
            _modeBadgeText.VerticalAlignment = VerticalAlignment.Center;
            modeRow.Children.Add(_modeBadgeText);

            _modeBadge.Child = modeRow;
            root.Children.Add(_modeBadge);

            // Collapsible body
            _bodyPanel = new StackPanel();
            _bodyPanel.Orientation = Orientation.Vertical;

            // Circular iOS vector tool grid (2x4)
            UniformGrid toolGrid = new UniformGrid();
            toolGrid.Columns = 2;

            AddIosToolBtn(toolGrid, ToolMode.Cursor,
                MakeVectorIcon("M4,2 L4,17 L8.5,13 L11.5,19 L14,17.8 L11,12 L16,12 Z", 12, true, 0),
                "Cursor / Click-Through (Ctrl+Shift+D)");
            AddIosToolBtn(toolGrid, ToolMode.Pen,
                MakeVectorIcon("M3,17 L5,12 L14,3 L17,6 L8,15 Z M12.5,4.5 L15.5,7.5", 13, false, 1.6),
                "Pen (Ctrl+Shift+P)");
            AddIosToolBtn(toolGrid, ToolMode.Highlighter,
                MakeVectorIcon("M4,15 L12,7 L16,11 L8,19 Z M2,18 L6,18", 13, false, 1.7),
                "Highlighter (Ctrl+Shift+H)");
            AddIosToolBtn(toolGrid, ToolMode.Arrow,
                MakeVectorIcon("M4,16 L16,4 M9,4 L16,4 L16,11", 12.5, false, 1.8),
                "Arrow — hold Shift to snap (Ctrl+Shift+A)");
            AddIosToolBtn(toolGrid, ToolMode.Line,
                MakeVectorIcon("M4,16 L16,4", 12, false, 1.8),
                "Line — hold Shift to snap");
            AddIosToolBtn(toolGrid, ToolMode.Rect,
                MakeVectorIcon("M3,5 A2,2 0 0 1 5,3 L15,3 A2,2 0 0 1 17,5 L17,15 A2,2 0 0 1 15,17 L5,17 A2,2 0 0 1 3,15 Z", 12.5, false, 1.7),
                "Rectangle — hold Shift for square (Ctrl+Shift+R)");
            AddIosToolBtn(toolGrid, ToolMode.Ellipse,
                MakeVectorIcon("M10,3 A7,7 0 1 0 10,17 A7,7 0 1 0 10,3 Z", 12.5, false, 1.7),
                "Ellipse — hold Shift for circle");
            AddIosToolBtn(toolGrid, ToolMode.Text,
                MakeVectorIcon("M4,4 L16,4 M10,4 L10,16 M7,16 L13,16", 12, false, 1.8),
                "Text (Ctrl+Shift+T)");

            _bodyPanel.Children.Add(toolGrid);

            // Eraser capsule pill
            Button eraserBtn = MakeIosPillBtn(null, "Eraser — click or drag over strokes (Ctrl+Shift+E)", 25);
            StackPanel eraserRow = new StackPanel();
            eraserRow.Orientation = Orientation.Horizontal;
            eraserRow.HorizontalAlignment = HorizontalAlignment.Center;
            UIElement erIcon = MakeVectorIcon("M3,14 L10,7 L16,13 L11,18 L6,18 Z M9,18 L17,18", 11, false, 1.5);
            eraserRow.Children.Add(erIcon);
            TextBlock erTxt = new TextBlock();
            erTxt.Text = " Erase";
            erTxt.FontSize = 10;
            erTxt.FontWeight = FontWeights.Medium;
            erTxt.Foreground = Brushes.White;
            erTxt.VerticalAlignment = VerticalAlignment.Center;
            eraserRow.Children.Add(erTxt);
            eraserBtn.Content = eraserRow;
            eraserBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.SetTool(ToolMode.Eraser); };
            _toolButtons[ToolMode.Eraser] = eraserBtn;
            _bodyPanel.Children.Add(eraserBtn);

            _bodyPanel.Children.Add(MakeIosDivider());

            // Apple PencilKit-style 8 color dots (2x4) inside frosted capsule
            Border colorTray = new Border();
            colorTray.Background = IosCapsuleTrack;
            colorTray.CornerRadius = new CornerRadius(12);
            colorTray.Padding = new Thickness(3, 4, 3, 4);

            UniformGrid colorGrid = new UniformGrid();
            colorGrid.Columns = 4;

            Color[] palette = new Color[]
            {
                Color.FromRgb(0xFF, 0x3B, 0x30), // iOS Red
                Color.FromRgb(0xFF, 0xCC, 0x00), // iOS Yellow
                Color.FromRgb(0x34, 0xC7, 0x59), // iOS Green
                Color.FromRgb(0x5A, 0xC8, 0xFA), // iOS Teal
                Color.FromRgb(0x00, 0x7A, 0xFF), // iOS Blue
                Color.FromRgb(0xAF, 0x52, 0xDE), // iOS Purple
                Color.FromRgb(0xFF, 0xFF, 0xFF), // White
                Color.FromRgb(0x1C, 0x1C, 0x1E)  // Ink Black
            };

            for (int i = 0; i < palette.Length; i++)
            {
                Color c = palette[i];
                Border outerRing = new Border();
                outerRing.Width = 13.5;
                outerRing.Height = 13.5;
                outerRing.CornerRadius = new CornerRadius(7);
                outerRing.Margin = new Thickness(0.5, 2, 0.5, 2);
                outerRing.Padding = new Thickness(1.5);
                outerRing.BorderThickness = new Thickness(1.5);
                outerRing.BorderBrush = Brushes.Transparent;
                outerRing.Cursor = Cursors.Hand;

                Ellipse dot = new Ellipse();
                dot.Fill = new SolidColorBrush(c);
                outerRing.Child = dot;

                outerRing.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    _controller.SetColor(c);
                    e.Handled = true;
                };
                _colorSwatches.Add(new KeyValuePair<Color, Border>(c, outerRing));
                colorGrid.Children.Add(outerRing);
            }
            colorTray.Child = colorGrid;
            _bodyPanel.Children.Add(colorTray);

            _bodyPanel.Children.Add(MakeIosDivider());

            // Brush size capsule track
            Border sizeTray = new Border();
            sizeTray.Background = IosCapsuleTrack;
            sizeTray.CornerRadius = new CornerRadius(10);
            sizeTray.Padding = new Thickness(2, 2, 2, 2);

            StackPanel sizeRow = new StackPanel();
            sizeRow.Orientation = Orientation.Horizontal;
            sizeRow.HorizontalAlignment = HorizontalAlignment.Center;

            double[] sizes = new double[] { 3, 6, 11, 18 };
            double[] dotVis = new double[] { 4, 6, 8.5, 11 };
            for (int i = 0; i < sizes.Length; i++)
            {
                double sz = sizes[i];
                Button sb = new Button();
                sb.Width = 14;
                sb.Height = 18;
                sb.Padding = new Thickness(0);
                sb.Margin = new Thickness(0.5, 0, 0.5, 0);
                sb.BorderThickness = new Thickness(0);
                sb.Background = Brushes.Transparent;
                sb.Cursor = Cursors.Hand;
                sb.ToolTip = string.Format("Size {0}px (or scroll wheel)", sz);
                sb.Template = BuildRoundedButtonTemplate(7);

                Ellipse dot = new Ellipse();
                dot.Width = dotVis[i];
                dot.Height = dotVis[i];
                dot.Fill = Brushes.White;
                sb.Content = dot;

                sb.Click += delegate(object s, RoutedEventArgs e) { _controller.SetBrushSize(sz); };
                _sizeButtons.Add(new KeyValuePair<double, Button>(sz, sb));
                sizeRow.Children.Add(sb);
            }
            sizeTray.Child = sizeRow;
            _bodyPanel.Children.Add(sizeTray);

            _sizeLabel = new TextBlock();
            _sizeLabel.FontSize = 9;
            _sizeLabel.Foreground = CreateBrush(0xAA, 0xEB, 0xEB, 0xF5);
            _sizeLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _sizeLabel.Margin = new Thickness(0, 2, 0, 1);
            _bodyPanel.Children.Add(_sizeLabel);

            _bodyPanel.Children.Add(MakeIosDivider());

            // Undo / Redo circular buttons
            UniformGrid historyGrid = new UniformGrid();
            historyGrid.Columns = 2;

            _undoBtn = MakeIosCircleBtn(
                MakeVectorIcon("M7,7 L3,11 L7,15 M3,11 L13,11 A4,4 0 0 1 13,17 L10,17", 12, false, 1.7),
                "Undo (Ctrl+Shift+Z / Ctrl+Z)");
            _undoBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.Undo(); };
            historyGrid.Children.Add(_undoBtn);

            _redoBtn = MakeIosCircleBtn(
                MakeVectorIcon("M13,7 L17,11 L13,15 M17,11 L7,11 A4,4 0 0 0 7,17 L10,17", 12, false, 1.7),
                "Redo (Ctrl+Y)");
            _redoBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.Redo(); };
            historyGrid.Children.Add(_redoBtn);

            _bodyPanel.Children.Add(historyGrid);

            // Clear / Hide Ink circular buttons
            UniformGrid viewGrid = new UniformGrid();
            viewGrid.Columns = 2;

            Button clearBtn = MakeIosCircleBtn(
                MakeVectorIcon("M4,6 L16,6 M6,6 L7,17 L13,17 L14,6 M8,3 L12,3", 12, false, 1.6),
                "Clear all drawings (Ctrl+Shift+C)");
            clearBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ClearAll(); };
            viewGrid.Children.Add(clearBtn);

            _eyeBtn = MakeIosCircleBtn(
                MakeVectorIcon("M2,10 C4.5,5.5 15.5,5.5 18,10 C15.5,14.5 4.5,14.5 2,10 Z M10,8 A2,2 0 1 0 10,12 A2,2 0 1 0 10,8 Z", 13, false, 1.6),
                "Hide / Show ink (Ctrl+Shift+V)");
            _eyeBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ToggleInkVisible(); };
            viewGrid.Children.Add(_eyeBtn);

            _bodyPanel.Children.Add(viewGrid);

            // Board cycle pill
            _boardBtn = MakeIosPillBtn("Glass", "Cycle board: Transparent / Dark / White", 22);
            _boardBtn.FontSize = 9.5;
            _boardBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.CycleBoardMode(); };
            _bodyPanel.Children.Add(_boardBtn);

            // OBS Stealth pill
            _obsBtn = MakeIosPillBtn("OBS Bar", "Hide this toolbar from OBS capture while keeping drawings visible (Ctrl+Shift+O)", 22);
            _obsBtn.FontSize = 9.5;
            _obsBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ToggleObsStealth(); };
            _bodyPanel.Children.Add(_obsBtn);

            // 1-click reversible Style toggle pill
            _styleBtn = MakeIosPillBtn("iOS UI", "Switch between iOS Glass and Classic UI (reversible anytime)", 20);
            _styleBtn.FontSize = 9;
            _styleBtn.Foreground = CreateBrush(0xCC, 0xEB, 0xEB, 0xF5);
            _styleBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ToggleUiStyle(); };
            _bodyPanel.Children.Add(_styleBtn);

            _bodyPanel.Children.Add(MakeIosDivider());

            // Close pill
            Button closeBtn = MakeIosPillBtn("Exit", "Quit QuickPen", 22);
            closeBtn.FontSize = 9.5;
            closeBtn.Foreground = CreateBrush(0xFF, 0xFF, 0x45, 0x3A);
            closeBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.Shutdown(); };
            _bodyPanel.Children.Add(closeBtn);

            root.Children.Add(_bodyPanel);
            outer.Child = root;
            Content = outer;
        }

        private void AddIosToolBtn(UniformGrid grid, ToolMode mode, UIElement icon, string tooltip)
        {
            Button btn = MakeIosCircleBtn(icon, tooltip);
            btn.Click += delegate(object s, RoutedEventArgs e) { _controller.SetTool(mode); };
            _toolButtons[mode] = btn;
            grid.Children.Add(btn);
        }

        private static Button MakeIosCircleBtn(UIElement icon, string tooltip)
        {
            Button btn = new Button();
            btn.Content = icon;
            btn.ToolTip = tooltip;
            btn.Foreground = Brushes.White;
            btn.Background = IosGlassBtnIdle;
            btn.BorderThickness = new Thickness(0);
            btn.Margin = new Thickness(2);
            btn.Width = 28;
            btn.Height = 28;
            btn.Cursor = Cursors.Hand;
            btn.Template = BuildRoundedButtonTemplate(14);
            return btn;
        }

        private static Button MakeIosPillBtn(object content, string tooltip, double height)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.ToolTip = tooltip;
            btn.Foreground = Brushes.White;
            btn.Background = IosGlassBtnIdle;
            btn.BorderThickness = new Thickness(0);
            btn.Margin = new Thickness(1, 2, 1, 1);
            btn.Height = height;
            btn.FontFamily = new FontFamily("Segoe UI");
            btn.FontWeight = FontWeights.Medium;
            btn.Cursor = Cursors.Hand;
            btn.Template = BuildRoundedButtonTemplate(height * 0.5);
            return btn;
        }

        private static Border MakeIosDivider()
        {
            Border d = new Border();
            d.Height = 1;
            d.Background = CreateBrush(0x22, 0xFF, 0xFF, 0xFF);
            d.Margin = new Thickness(8, 5, 8, 5);
            return d;
        }

        private void BuildClassicUI()
        {
            Border outer = new Border();
            outer.Margin = new Thickness(10);
            outer.Background = ClassicPanelBgBrush;
            outer.BorderBrush = ClassicPanelBorderBrush;
            outer.BorderThickness = new Thickness(1);
            outer.CornerRadius = new CornerRadius(14);
            outer.Padding = new Thickness(6, 7, 6, 7);

            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.BlurRadius = 16;
            shadow.ShadowDepth = 3;
            shadow.Opacity = 0.55;
            outer.Effect = shadow;

            StackPanel root = new StackPanel();
            root.Orientation = Orientation.Vertical;
            root.Width = 54;

            DockPanel header = new DockPanel();
            header.Cursor = Cursors.SizeAll;
            header.Background = Brushes.Transparent;
            header.Margin = new Thickness(0, 0, 0, 4);
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };

            TextBlock grip = new TextBlock();
            grip.Text = "⋮⋮ QP";
            grip.FontSize = 9.5;
            grip.FontWeight = FontWeights.Bold;
            grip.Foreground = CreateBrush(0xCC, 0xCB, 0xD5, 0xE1);
            grip.VerticalAlignment = VerticalAlignment.Center;
            grip.HorizontalAlignment = HorizontalAlignment.Left;
            DockPanel.SetDock(grip, Dock.Left);

            _collapseBtn = MakeMiniHeaderBtn("–", "Collapse / Expand");
            _collapseBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _collapsed = !_collapsed;
                _bodyPanel.Visibility = _collapsed ? Visibility.Collapsed : Visibility.Visible;
                _collapseBtn.Content = _collapsed ? "+" : "–";
            };
            DockPanel.SetDock(_collapseBtn, Dock.Right);

            header.Children.Add(_collapseBtn);
            header.Children.Add(grip);
            root.Children.Add(header);

            _modeBadge = new Border();
            _modeBadge.CornerRadius = new CornerRadius(6);
            _modeBadge.Padding = new Thickness(2, 3, 2, 3);
            _modeBadge.Margin = new Thickness(1, 0, 1, 6);
            _modeBadge.Cursor = Cursors.Hand;
            _modeBadge.ToolTip = "Click or press Ctrl+Shift+D to toggle Draw / Click-Through";
            _modeBadge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                _controller.ToggleDrawMode();
                e.Handled = true;
            };

            _modeBadgeText = new TextBlock();
            _modeBadgeText.FontSize = 9;
            _modeBadgeText.FontWeight = FontWeights.Bold;
            _modeBadgeText.Foreground = Brushes.White;
            _modeBadgeText.HorizontalAlignment = HorizontalAlignment.Center;
            _modeBadge.Child = _modeBadgeText;
            root.Children.Add(_modeBadge);

            _bodyPanel = new StackPanel();
            _bodyPanel.Orientation = Orientation.Vertical;

            UniformGrid toolGrid = new UniformGrid();
            toolGrid.Columns = 2;

            AddClassicToolBtn(toolGrid, ToolMode.Cursor, "↖", "Cursor / Click-Through (Ctrl+Shift+D)");
            AddClassicToolBtn(toolGrid, ToolMode.Pen, "✎", "Pen (Ctrl+Shift+P)");
            AddClassicToolBtn(toolGrid, ToolMode.Highlighter, "▮", "Highlighter (Ctrl+Shift+H)");
            AddClassicToolBtn(toolGrid, ToolMode.Arrow, "↗", "Arrow — hold Shift to snap (Ctrl+Shift+A)");
            AddClassicToolBtn(toolGrid, ToolMode.Line, "╱", "Line — hold Shift to snap");
            AddClassicToolBtn(toolGrid, ToolMode.Rect, "▭", "Rectangle — hold Shift for square (Ctrl+Shift+R)");
            AddClassicToolBtn(toolGrid, ToolMode.Ellipse, "◯", "Ellipse — hold Shift for circle");
            AddClassicToolBtn(toolGrid, ToolMode.Text, "T", "Text (Ctrl+Shift+T)");

            _bodyPanel.Children.Add(toolGrid);

            Button eraserBtn = MakeClassicActionBtn("⌫ Erase", "Eraser — click or drag over strokes (Ctrl+Shift+E)");
            eraserBtn.Height = 24;
            eraserBtn.FontSize = 10;
            eraserBtn.Margin = new Thickness(1, 2, 1, 2);
            eraserBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.SetTool(ToolMode.Eraser); };
            _toolButtons[ToolMode.Eraser] = eraserBtn;
            _bodyPanel.Children.Add(eraserBtn);

            _bodyPanel.Children.Add(MakeClassicDivider());

            UniformGrid colorGrid = new UniformGrid();
            colorGrid.Columns = 4;
            colorGrid.Margin = new Thickness(0, 1, 0, 2);

            Color[] palette = new Color[]
            {
                Color.FromRgb(0xFF, 0x3B, 0x30),
                Color.FromRgb(0xFF, 0xCC, 0x00),
                Color.FromRgb(0x34, 0xC7, 0x59),
                Color.FromRgb(0x5A, 0xC8, 0xFA),
                Color.FromRgb(0x00, 0x7A, 0xFF),
                Color.FromRgb(0xAF, 0x52, 0xDE),
                Color.FromRgb(0xFF, 0xFF, 0xFF),
                Color.FromRgb(0x1C, 0x1C, 0x1E)
            };

            for (int i = 0; i < palette.Length; i++)
            {
                Color c = palette[i];
                Border ring = new Border();
                ring.Width = 12;
                ring.Height = 12;
                ring.CornerRadius = new CornerRadius(6);
                ring.Margin = new Thickness(1, 2, 1, 2);
                ring.Background = new SolidColorBrush(c);
                ring.BorderThickness = new Thickness(1.5);
                ring.BorderBrush = CreateBrush(0x55, 0xFF, 0xFF, 0xFF);
                ring.Cursor = Cursors.Hand;
                ring.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    _controller.SetColor(c);
                    e.Handled = true;
                };
                _colorSwatches.Add(new KeyValuePair<Color, Border>(c, ring));
                colorGrid.Children.Add(ring);
            }
            _bodyPanel.Children.Add(colorGrid);

            _bodyPanel.Children.Add(MakeClassicDivider());

            StackPanel sizeRow = new StackPanel();
            sizeRow.Orientation = Orientation.Horizontal;
            sizeRow.HorizontalAlignment = HorizontalAlignment.Center;
            sizeRow.Margin = new Thickness(0, 1, 0, 1);

            double[] sizes = new double[] { 3, 6, 11, 18 };
            double[] dotVis = new double[] { 4, 6, 9, 12 };
            for (int i = 0; i < sizes.Length; i++)
            {
                double sz = sizes[i];
                Button sb = new Button();
                sb.Width = 13;
                sb.Height = 18;
                sb.Padding = new Thickness(0);
                sb.Margin = new Thickness(0);
                sb.BorderThickness = new Thickness(0);
                sb.Background = Brushes.Transparent;
                sb.Cursor = Cursors.Hand;
                sb.ToolTip = string.Format("Size {0}px (or scroll wheel)", sz);
                sb.Template = BuildRoundedButtonTemplate(4);

                Ellipse dot = new Ellipse();
                dot.Width = dotVis[i];
                dot.Height = dotVis[i];
                dot.Fill = Brushes.White;
                sb.Content = dot;

                sb.Click += delegate(object s, RoutedEventArgs e) { _controller.SetBrushSize(sz); };
                _sizeButtons.Add(new KeyValuePair<double, Button>(sz, sb));
                sizeRow.Children.Add(sb);
            }
            _bodyPanel.Children.Add(sizeRow);

            _sizeLabel = new TextBlock();
            _sizeLabel.FontSize = 9;
            _sizeLabel.Foreground = CreateBrush(0xB0, 0xCB, 0xD5, 0xE1);
            _sizeLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _sizeLabel.Margin = new Thickness(0, 0, 0, 2);
            _bodyPanel.Children.Add(_sizeLabel);

            _bodyPanel.Children.Add(MakeClassicDivider());

            UniformGrid historyGrid = new UniformGrid();
            historyGrid.Columns = 2;

            _undoBtn = MakeClassicActionBtn("↶", "Undo (Ctrl+Shift+Z / Ctrl+Z)");
            _undoBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.Undo(); };
            historyGrid.Children.Add(_undoBtn);

            _redoBtn = MakeClassicActionBtn("↷", "Redo (Ctrl+Y)");
            _redoBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.Redo(); };
            historyGrid.Children.Add(_redoBtn);

            _bodyPanel.Children.Add(historyGrid);

            UniformGrid viewGrid = new UniformGrid();
            viewGrid.Columns = 2;

            Button clearBtn = MakeClassicActionBtn("🗑", "Clear all drawings (Ctrl+Shift+C)");
            clearBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ClearAll(); };
            viewGrid.Children.Add(clearBtn);

            _eyeBtn = MakeClassicActionBtn("👁", "Hide / Show ink (Ctrl+Shift+V)");
            _eyeBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ToggleInkVisible(); };
            viewGrid.Children.Add(_eyeBtn);

            _bodyPanel.Children.Add(viewGrid);

            _boardBtn = MakeClassicActionBtn("Transp.", "Cycle board: Transparent / Dark / White");
            _boardBtn.Height = 22;
            _boardBtn.FontSize = 9.5;
            _boardBtn.Margin = new Thickness(1, 2, 1, 1);
            _boardBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.CycleBoardMode(); };
            _bodyPanel.Children.Add(_boardBtn);

            _obsBtn = MakeClassicActionBtn("OBS Bar", "Hide this toolbar from OBS capture while keeping drawings visible (Ctrl+Shift+O)");
            _obsBtn.Height = 22;
            _obsBtn.FontSize = 9.5;
            _obsBtn.Margin = new Thickness(1, 1, 1, 1);
            _obsBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ToggleObsStealth(); };
            _bodyPanel.Children.Add(_obsBtn);

            _styleBtn = MakeClassicActionBtn("Classic", "Switch to iOS Glass UI");
            _styleBtn.Height = 20;
            _styleBtn.FontSize = 9;
            _styleBtn.Margin = new Thickness(1, 1, 1, 2);
            _styleBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.ToggleUiStyle(); };
            _bodyPanel.Children.Add(_styleBtn);

            _bodyPanel.Children.Add(MakeClassicDivider());

            Button closeBtn = MakeClassicActionBtn("✕ Exit", "Quit QuickPen");
            closeBtn.Height = 22;
            closeBtn.FontSize = 9.5;
            closeBtn.Foreground = CreateBrush(0xFF, 0xFC, 0xA5, 0xA5);
            closeBtn.Click += delegate(object s, RoutedEventArgs e) { _controller.Shutdown(); };
            _bodyPanel.Children.Add(closeBtn);

            root.Children.Add(_bodyPanel);
            outer.Child = root;
            Content = outer;
        }

        private void AddClassicToolBtn(UniformGrid grid, ToolMode mode, string symbol, string tooltip)
        {
            Button btn = MakeClassicActionBtn(symbol, tooltip);
            btn.Height = 25;
            btn.FontSize = 13;
            btn.Click += delegate(object s, RoutedEventArgs e) { _controller.SetTool(mode); };
            _toolButtons[mode] = btn;
            grid.Children.Add(btn);
        }

        private static Button MakeClassicActionBtn(string content, string tooltip)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.ToolTip = tooltip;
            btn.Foreground = Brushes.White;
            btn.Background = ButtonIdleBrush;
            btn.BorderThickness = new Thickness(0);
            btn.Margin = new Thickness(1);
            btn.Height = 24;
            btn.FontSize = 12;
            btn.FontFamily = new FontFamily("Segoe UI Symbol, Segoe UI");
            btn.Cursor = Cursors.Hand;
            btn.Template = BuildRoundedButtonTemplate(6);
            return btn;
        }

        private static Button MakeMiniHeaderBtn(string content, string tooltip)
        {
            Button btn = new Button();
            btn.Content = content;
            btn.ToolTip = tooltip;
            btn.Width = 16;
            btn.Height = 16;
            btn.FontSize = 10;
            btn.Foreground = CreateBrush(0xDD, 0xE2, 0xE8, 0xF0);
            btn.Background = ButtonIdleBrush;
            btn.BorderThickness = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.Template = BuildRoundedButtonTemplate(4);
            return btn;
        }

        private static Border MakeClassicDivider()
        {
            Border d = new Border();
            d.Height = 1;
            d.Background = CreateBrush(0x28, 0xFF, 0xFF, 0xFF);
            d.Margin = new Thickness(3, 4, 3, 4);
            return d;
        }

        private static ControlTemplate BuildRoundedButtonTemplate(double radius)
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            template.VisualTree = border;

            Trigger hover = new Trigger();
            hover.Property = UIElement.IsMouseOverProperty;
            hover.Value = true;
            Setter hoverOpacity = new Setter(UIElement.OpacityProperty, 0.82, "bd");
            hover.Setters.Add(hoverOpacity);
            template.Triggers.Add(hover);

            return template;
        }

        public void RefreshUI()
        {
            bool isIos = (_controller.CurrentUiStyle == UiStyle.Ios);
            ToolMode cur = _controller.CurrentTool;
            bool isDraw = (cur != ToolMode.Cursor);

            if (isIos)
            {
                _modeBadge.Background = isDraw ? IosDrawBadgeBrush : IosPassBadgeBrush;
                _modeBadgeText.Text = isDraw ? "Draw" : "Pass";
                if (_modeDot != null)
                {
                    _modeDot.Fill = isDraw ? Brushes.White : CreateBrush(0xAA, 0xEB, 0xEB, 0xF5);
                }
            }
            else
            {
                _modeBadge.Background = isDraw ? ClassicDrawBadgeBrush : ClassicCursorBadgeBrush;
                _modeBadgeText.Text = isDraw ? "DRAW" : "PASS";
            }

            Brush accent = isIos ? IosAccentBrush : ClassicAccentBrush;
            Brush idleBg = isIos ? IosGlassBtnIdle : CreateBrush(0x18, 0xFF, 0xFF, 0xFF);

            foreach (KeyValuePair<ToolMode, Button> kv in _toolButtons)
            {
                bool active = (kv.Key == cur);
                kv.Value.Background = active ? accent : idleBg;
            }

            Color activeColor = _controller.CurrentColor;
            for (int i = 0; i < _colorSwatches.Count; i++)
            {
                KeyValuePair<Color, Border> pair = _colorSwatches[i];
                bool selected = (pair.Key.R == activeColor.R && pair.Key.G == activeColor.G && pair.Key.B == activeColor.B);
                if (isIos)
                {
                    pair.Value.BorderBrush = selected ? Brushes.White : Brushes.Transparent;
                    pair.Value.BorderThickness = selected ? new Thickness(1.6) : new Thickness(1.0);
                }
                else
                {
                    pair.Value.BorderBrush = selected ? Brushes.White : CreateBrush(0x55, 0xFF, 0xFF, 0xFF);
                    pair.Value.BorderThickness = selected ? new Thickness(2.2) : new Thickness(1.0);
                }
            }

            double sz = _controller.BrushSize;
            for (int i = 0; i < _sizeButtons.Count; i++)
            {
                KeyValuePair<double, Button> pair = _sizeButtons[i];
                bool selected = Math.Abs(pair.Key - sz) < 0.75;
                pair.Value.Background = selected ? accent : ButtonIdleBrush;
            }
            _sizeLabel.Text = string.Format("{0:0.#} px", sz);

            _undoBtn.IsEnabled = _controller.CanUndo;
            _undoBtn.Opacity = _controller.CanUndo ? 1.0 : 0.32;
            _redoBtn.IsEnabled = _controller.CanRedo;
            _redoBtn.Opacity = _controller.CanRedo ? 1.0 : 0.32;

            _eyeBtn.Background = _controller.InkVisible ? idleBg : (isIos ? IosWarnAmber : CreateBrush(0xAA, 0xD9, 0x77, 0x06));

            BoardMode bm = _controller.CurrentBoardMode;
            if (bm == BoardMode.Transparent)
            {
                _boardBtn.Content = isIos ? "Clear Bg" : "Transp.";
                _boardBtn.Background = idleBg;
            }
            else if (bm == BoardMode.DarkBoard)
            {
                _boardBtn.Content = "Dark Bg";
                _boardBtn.Background = CreateBrush(0xFF, 0x2C, 0x2C, 0x2E);
            }
            else
            {
                _boardBtn.Content = "White Bg";
                _boardBtn.Background = CreateBrush(0xFF, 0x63, 0x63, 0x66);
            }

            if (_controller.ObsStealth)
            {
                _obsBtn.Content = "OBS: Hide";
                _obsBtn.Background = StealthOnBrush;
            }
            else
            {
                _obsBtn.Content = "OBS: Show";
                _obsBtn.Background = idleBg;
            }

            if (_styleBtn != null)
            {
                _styleBtn.Content = isIos ? "UI: iOS" : "UI: Classic";
                _styleBtn.Background = idleBg;
            }
        }
    }

    public static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        public static void Main()
        {
            bool createdNew = false;
            try
            {
                _mutex = new Mutex(true, "Global\\QuickPen_SingleInstance_Mutex", out createdNew);
            }
            catch
            {
                createdNew = true;
            }

            if (!createdNew)
            {
                return;
            }

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                AppController controller = new AppController();
                controller.Initialize();

                app.Run();
            }
            finally
            {
                if (_mutex != null)
                {
                    try
                    {
                        _mutex.ReleaseMutex();
                    }
                    catch
                    {
                    }
                    _mutex.Dispose();
                }
            }
        }
    }
}
