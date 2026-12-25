using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using VKTools.Core.Spec;
using Binding = System.Windows.Data.Binding;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace VKTools.Revit.UI
{
    /// <summary>Строка таблицы этажей: уровень модели, сколько на нём элементов, своё значение этажа.</summary>
    internal sealed class FloorRow : INotifyPropertyChanged
    {
        private string _value;

        public FloorRow(string level, int count, bool inModel, string value)
        {
            Level = level;
            Count = inModel ? count.ToString(System.Globalization.CultureInfo.InvariantCulture) : "нет в модели";
            _value = value;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Level { get; }

        public string Count { get; }

        /// <summary>Своё значение этажа; пусто — имя уровня как есть.</summary>
        public string Value
        {
            get => _value;
            set
            {
                string v = (value ?? string.Empty).Trim();
                if (v == _value) return;
                _value = v;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Result)));
            }
        }

        /// <summary>Что получит параметр этажа.</summary>
        public string Result => _value.Length > 0 ? _value : Level;
    }

    /// <summary>Параметр в выпадающем списке «Параметр системы» / «Параметр этажа».</summary>
    internal sealed class ParamOption
    {
        public ParamOption(ParamKey key, string text)
        {
            Key = key;
            Text = text;
        }

        public ParamKey Key { get; }

        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>Вкладка «Настройка» окна «Система и этаж»: параметры, изоляция, перенос во вложенные, категории, таблица этажей.</summary>
    internal sealed class SystemFloorPanel : DockPanel
    {
        private static readonly (string Name, string Label)[] KnownCategories =
        {
            ("OST_PipeCurves", "Трубы"),
            ("OST_FlexPipeCurves", "Гибкие трубы"),
            ("OST_PipeFitting", "Соединительные детали"),
            ("OST_PipeAccessory", "Арматура"),
            ("OST_MechanicalEquipment", "Оборудование"),
            ("OST_PlumbingFixtures", "Сантехнические приборы"),
            ("OST_Sprinklers", "Спринклеры"),
        };

        private const string NoMirror = "— не писать —";
        private const string ZoneNone = "— не писать —";
        private const string ZoneRoom = "помещение АР (как «Р_Номер помещения»)";
        private const string ZoneFloor = "этаж (как параметр этажа)";
        private const string ZoneElevation = "реальная отметка элемента (ниже / выше границы)";

        private readonly CheckBox _writeSystem;
        private readonly ComboBox _systemParam;
        private readonly ComboBox _mirrorParam;
        private readonly CheckBox _writeFloor;
        private readonly CheckBox _keepFloor;
        private readonly CheckBox _keepSystem;
        private readonly ComboBox _floorParam;
        private readonly CheckBox _insulation;
        private readonly CheckBox _writeRoom;
        private readonly ComboBox _zone;
        private readonly WrapPanel _elevation;
        private readonly TextBox _zoneLimit;
        private readonly TextBox _zoneBelow;
        private readonly TextBox _zoneAbove;
        private readonly TextBlock _zoneLimitNote;
        private double _limit;   // последняя верная граница: опечатка в поле её не сбрасывает
        private readonly CheckBox _chainNested;
        private readonly TextBlock _nestedNote;
        private readonly WrapPanel _categoryPanel;
        private readonly List<(string Name, CheckBox Box)> _categories = new List<(string, CheckBox)>();
        private readonly DataGrid _floors;
        private readonly ObservableCollection<FloorRow> _rows = new ObservableCollection<FloorRow>();
        private readonly List<ParamOption> _options = new List<ParamOption>();
        private bool _loading;

        public SystemFloorPanel()
        {
            var top = new StackPanel { Margin = new Thickness(0, 4, 0, 6) };
            DockPanel.SetDock(top, Dock.Top);

            var system = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            _writeSystem = new CheckBox { Content = "Писать систему в", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Width = 150,
                ToolTip = "Значение — «Сокращение для системы» элемента (у трубы без системы — сокращение типа системы, у фитинга и арматуры — у соседей до 3 шагов)." };
            _systemParam = ParamCombo();
            system.Children.Add(_writeSystem);
            system.Children.Add(_systemParam);
            _keepSystem = new CheckBox { Content = "Заполненную систему не менять", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
                ToolTip = "Система пишется только в пустые. Отметьте, если в спецификации раздел выверен иначе, чем в модели (например «К4» при типе системы К4.1)."
                    + " Не отмечено — после переименования системы значение обновится." };
            system.Children.Add(_keepSystem);
            top.Children.Add(system);

            var mirror = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            mirror.Children.Add(new TextBlock { Text = "и тем же значением в", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 6, 0), Width = 130 });
            _mirrorParam = ParamCombo();
            _mirrorParam.ToolTip = "Второй параметр системы — только у элементов, где он есть (например LSR_Имя системы для старых спецификаций). Нет в проекте — не пишется.";
            mirror.Children.Add(_mirrorParam);
            top.Children.Add(mirror);

            var floor = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            _writeFloor = new CheckBox { Content = "Писать этаж в", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Width = 150,
                ToolTip = "Значение — имя уровня элемента («Уровень», «Базовый уровень», «Опорный уровень» или «Уровень спецификации») или своё значение из таблицы ниже." };
            _floorParam = ParamCombo();
            floor.Children.Add(_writeFloor);
            floor.Children.Add(_floorParam);
            _keepFloor = new CheckBox { Content = "Заполненный этаж не менять", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
                ToolTip = "Этаж пишется только в пустые. Снимите, если элементы переставили на другой этаж или изменилась таблица этажей ниже:"
                    + " тогда этаж всех элементов станет равен их уровню, и строки могут перейти между «ниже» и «выше»." };
            floor.Children.Add(_keepFloor);
            top.Children.Add(floor);

            _insulation = new CheckBox { Content = "Изоляция труб получает систему и этаж своей трубы или фитинга (основы)", Margin = new Thickness(0, 0, 0, 4) };
            top.Children.Add(_insulation);
            _writeRoom = new CheckBox
            {
                Content = ReportWindow.Caption($"Писать «{Core.Config.ParamProfile.RoomName}» по помещениям АР (модель и загруженные связи)"),
                ToolTip = "Для спецификации по помещению (например, насосной) в «Создать спецификацию». Номер помещения; если номер в АР повторяется — с именем,"
                    + " а если повторяется и так — с уровнем. Элементу вне помещений номер не пишется, заполненный не стирается (список — в замечаниях).",
                Margin = new Thickness(0, 0, 0, 4),
            };
            top.Children.Add(_writeRoom);
            var zone = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            zone.Children.Add(new TextBlock { Text = $"Писать «{Core.Config.ParamProfile.ZoneName}» из", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Width = 150 });
            _zone = new ComboBox
            {
                Width = 360,
                ToolTip = "Зона — для «Создать спецификацию» по зонам (например «Насосная», «Ниже 0,000», «Паркинг»): помещение АР, этаж, реальная отметка или любой текстовый параметр "
                    + "с вашей разметкой (ADSK_Группирование и т. п.; экземпляра, иначе типа). Вложенные получают зону родителя, изоляция — основы.",
            };
            zone.Children.Add(_zone);
            top.Children.Add(zone);
            _elevation = new WrapPanel { Margin = new Thickness(20, 0, 0, 6), Visibility = Visibility.Collapsed,
                ToolTip = "По середине трубы, точке вставки детали или прибора — не по уровню: кран 5 этажа, привязанный к уровню −1, попадёт в «выше»." };
            _zoneLimit = ElevationBox(70);
            _zoneBelow = ElevationBox(130);
            _zoneAbove = ElevationBox(130);
            _zoneLimitNote = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.DarkRed };
            foreach ((string text, TextBox box) in new[] { ("Граница, м от базовой точки проекта:", _zoneLimit), ("ниже —", _zoneBelow), ("на границе и выше —", _zoneAbove) })
            {
                _elevation.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
                _elevation.Children.Add(box);
            }
            _elevation.Children.Add(_zoneLimitNote);
            top.Children.Add(_elevation);
            _chainNested = new CheckBox { Content = "Затем перенести во вложенные в той же операции", Margin = new Thickness(0, 0, 0, 0) };
            top.Children.Add(_chainNested);
            _nestedNote = new TextBlock { Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 6) };
            top.Children.Add(_nestedNote);

            top.Children.Add(new TextBlock { Text = "Категории:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2) });
            _categoryPanel = new WrapPanel();
            foreach ((string name, string label) in KnownCategories) AddCategory(name, label);
            top.Children.Add(_categoryPanel);
            top.Children.Add(new TextBlock
            {
                Text = "Этажи: в колонке «Своё значение» впишите, что писать вместо имени уровня (например «01 этаж» для «Этаж 01 (+0.000)»). Пусто — имя уровня как есть. "
                    + "Вложенные семейства здесь не пишутся — они получают значения от родителя переносом во вложенные.",
                Foreground = Brushes.DimGray,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
            });
            Children.Add(top);

            _floors = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalGridLinesBrush = Brushes.Gainsboro,
                RowHeaderWidth = 0,
                ItemsSource = _rows,
            };
            DataGridTextColumn level = ReportWindow.TextColumn("Уровень", nameof(FloorRow.Level), 340);
            level.IsReadOnly = true;
            DataGridTextColumn count = ReportWindow.TextColumn("Элементов", nameof(FloorRow.Count), 100);
            count.IsReadOnly = true;
            var value = new DataGridTextColumn
            {
                Header = "Своё значение",
                Binding = new Binding(nameof(FloorRow.Value)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus },
                Width = new DataGridLength(260),
            };
            DataGridTextColumn result = ReportWindow.TextColumn("Будет записано", nameof(FloorRow.Result), 340);
            result.IsReadOnly = true;
            _floors.Columns.Add(level);
            _floors.Columns.Add(count);
            _floors.Columns.Add(value);
            _floors.Columns.Add(result);
            Children.Add(_floors);

            foreach (CheckBox box in new[] { _writeSystem, _writeFloor, _keepFloor, _keepSystem, _insulation, _writeRoom, _chainNested }) box.Click += (s, e) => RaiseChanged();
            _systemParam.SelectionChanged += (s, e) => RaiseChanged();
            _floorParam.SelectionChanged += (s, e) => RaiseChanged();
            _mirrorParam.SelectionChanged += (s, e) => RaiseChanged();
            _zone.SelectionChanged += (s, e) =>
            {
                ShowElevation();
                RaiseChanged();
            };
            foreach (TextBox box in new[] { _zoneLimit, _zoneBelow, _zoneAbove })
            {
                box.TextChanged += (s, e) =>
                {
                    CheckLimit();
                    RaiseChanged();
                };
            }
        }

        private static readonly char[] LineBreaks = { '\t', '\r', '\n' };

        private static TextBox ElevationBox(double width) =>
            new TextBox { Width = width, Margin = new Thickness(0, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };

        private void ShowElevation() => _elevation.Visibility = Equals(_zone.SelectedItem, ZoneElevation) ? Visibility.Visible : Visibility.Collapsed;

        private void CheckLimit()
        {
            double? limit = SystemFloorSettings.ParseElevation(_zoneLimit.Text);
            if (limit.HasValue) _limit = limit.Value;
            _zoneLimitNote.Text = limit.HasValue ? string.Empty : "Граница — не число, действует " + SystemFloorSettings.ElevationText(_limit) + ".";
        }

        /// <summary>Название зоны из поля; пустое — умолчание (зона без названия выпала бы из спецификаций).</summary>
        private static string ZoneTitle(TextBox box, string fallback)
        {
            string text = string.Join(" ", box.Text.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries)).Trim();
            return text.Length > 0 ? text : fallback;
        }

        /// <summary>Пользователь поменял настройку (не загрузка).</summary>
        public event EventHandler? Changed;

        /// <summary>Показать настройку окна; варианты параметров и уровни — из последнего анализа.</summary>
        public void Load(SpecOptions options, IEnumerable<ParamCandidate> candidates, IReadOnlyDictionary<string, int> levels)
        {
            _loading = true;
            try
            {
                SystemFloorSettings sf = options.SystemFloor;
                _options.Clear();
                foreach (ParamCandidate c in candidates)
                {
                    if (_options.Any(o => o.Key.Equals(c.Key))) continue;
                    _options.Add(new ParamOption(c.Key, c.Nested > 0 ? $"{c.Name} ({c.KindText})" : $"{c.Name} ({c.KindText}, в модели не найден)"));
                }
                foreach (ParamKey? key in new[] { sf.SystemParam, sf.FloorParam, sf.MirrorParam, sf.ZoneParam })
                {
                    if (key != null && !_options.Any(o => o.Key.Equals(key))) _options.Add(new ParamOption(key, $"{key.Name} ({key.KindText})"));
                }
                _options.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Text, b.Text));
                Fill(_systemParam, sf.SystemParam);
                Fill(_floorParam, sf.FloorParam);
                var mirrorItems = new List<object> { NoMirror };
                mirrorItems.AddRange(_options);
                _mirrorParam.ItemsSource = mirrorItems;
                _mirrorParam.SelectedItem = sf.MirrorParam == null ? NoMirror : (object?)_options.FirstOrDefault(o => o.Key.Equals(sf.MirrorParam)) ?? NoMirror;
                var zoneItems = new List<object> { ZoneNone, ZoneRoom, ZoneFloor, ZoneElevation };
                zoneItems.AddRange(_options.Where(o => o.Key.Name != Core.Config.ParamProfile.ZoneName));
                _zone.ItemsSource = zoneItems;
                _zone.SelectedItem = sf.Zone switch
                {
                    ZoneSource.Room => ZoneRoom,
                    ZoneSource.Floor => ZoneFloor,
                    ZoneSource.Elevation => ZoneElevation,
                    ZoneSource.Param => (object?)_options.FirstOrDefault(o => o.Key.Equals(sf.ZoneParam)) ?? ZoneNone,
                    _ => ZoneNone,
                };
                _limit = sf.ZoneLimit;
                _zoneLimit.Text = SystemFloorSettings.ElevationText(sf.ZoneLimit);
                _zoneBelow.Text = sf.ZoneBelow;
                _zoneAbove.Text = sf.ZoneAbove;
                ShowElevation();
                CheckLimit();
                _writeSystem.IsChecked = sf.WriteSystem;
                _writeFloor.IsChecked = sf.WriteFloor;
                _keepFloor.IsChecked = sf.KeepFloor;
                _keepSystem.IsChecked = sf.KeepSystem;
                _insulation.IsChecked = sf.Insulation;
                _writeRoom.IsChecked = sf.WriteRoom;
                _chainNested.IsChecked = sf.ChainNested;
                _nestedNote.Text = (options.NestedParams.Count == 0 ? "Параметры переноса не выбраны" : "Переносятся: " + string.Join(", ", options.NestedParams.Select(k => k.Name)))
                    + (options.NestedSavedInProject ? " (настройка «Перенос во вложенные» в модели)." : " (по умолчанию). Изменить — в окне «Перенос во вложенные».");

                foreach (string name in sf.Categories.Where(n => _categories.All(c => c.Name != n))) AddCategory(name, name);
                foreach ((string name, CheckBox box) in _categories) box.IsChecked = sf.Categories.Contains(name);

                var values = sf.Floors.Where(f => f.Level.Length > 0).GroupBy(f => f.Level).ToDictionary(g => g.Key, g => g.Last().Value);
                foreach (FloorRow row in _rows) row.PropertyChanged -= OnRowChanged;
                _rows.Clear();
                foreach (KeyValuePair<string, int> level in levels)
                {
                    _rows.Add(new FloorRow(level.Key, level.Value, true, values.TryGetValue(level.Key, out string? v) ? v : string.Empty));
                }
                foreach (KeyValuePair<string, string> stored in values.Where(p => !levels.ContainsKey(p.Key) && p.Value.Length > 0))
                {
                    _rows.Add(new FloorRow(stored.Key, 0, false, stored.Value));
                }
                foreach (FloorRow row in _rows) row.PropertyChanged += OnRowChanged;
            }
            finally
            {
                _loading = false;
            }
        }

        /// <summary>Перенести настройку окна в <paramref name="options"/>.</summary>
        public void ApplyTo(SpecOptions options)
        {
            _floors.CommitEdit(DataGridEditingUnit.Row, true);
            SystemFloorSettings sf = options.SystemFloor.Clone();
            sf.SystemParam = (_systemParam.SelectedItem as ParamOption)?.Key;
            sf.FloorParam = (_floorParam.SelectedItem as ParamOption)?.Key;
            sf.MirrorParam = (_mirrorParam.SelectedItem as ParamOption)?.Key;
            sf.WriteSystem = _writeSystem.IsChecked == true;
            sf.WriteFloor = _writeFloor.IsChecked == true;
            sf.KeepFloor = _keepFloor.IsChecked == true;
            sf.KeepSystem = _keepSystem.IsChecked == true;
            sf.Insulation = _insulation.IsChecked == true;
            sf.WriteRoom = _writeRoom.IsChecked == true;
            object? zone = _zone.SelectedItem;
            sf.Zone = zone is ParamOption ? ZoneSource.Param : Equals(zone, ZoneRoom) ? ZoneSource.Room : Equals(zone, ZoneFloor) ? ZoneSource.Floor
                : Equals(zone, ZoneElevation) ? ZoneSource.Elevation : ZoneSource.None;
            sf.ZoneLimit = _limit;
            sf.ZoneBelow = ZoneTitle(_zoneBelow, SystemFloorSettings.DefaultZoneBelow);
            sf.ZoneAbove = ZoneTitle(_zoneAbove, SystemFloorSettings.DefaultZoneAbove);
            sf.ZoneParam = (zone as ParamOption)?.Key;
            sf.ChainNested = _chainNested.IsChecked == true;
            sf.Categories = _categories.Where(c => c.Box.IsChecked == true).Select(c => c.Name).ToList();
            sf.Floors = _rows.Where(r => r.Value.Length > 0).Select(r => new FloorRename(r.Level, r.Value)).ToList();
            options.SystemFloor = sf;
        }

        private void AddCategory(string name, string label)
        {
            var box = new CheckBox { Content = label, Margin = new Thickness(0, 0, 14, 2), ToolTip = name };
            box.Click += (s, e) => RaiseChanged();
            _categories.Add((name, box));
            _categoryPanel.Children.Add(box);
        }

        private void Fill(ComboBox combo, ParamKey? selected)
        {
            combo.ItemsSource = null;
            combo.ItemsSource = _options.ToList();
            combo.SelectedItem = selected == null ? null : _options.FirstOrDefault(o => o.Key.Equals(selected));
        }

        private static ComboBox ParamCombo() => new ComboBox
        {
            Width = 360,
            ToolTip = "Текстовые параметры экземпляра, найденные у элементов отмеченных категорий и у изоляции (общие и параметры проекта).",
        };

        private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(FloorRow.Value)) RaiseChanged();
        }

        private void RaiseChanged()
        {
            if (!_loading) Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
