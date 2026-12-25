using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VKTools.Core.Config;
using VKTools.Core.Spec;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace VKTools.Revit.UI
{
    /// <summary>Вкладка «Настройка» модулей с таблицей в модели (изоляция, запас, имена труб): то, что окну нужно от неё.</summary>
    internal interface ISpecTablePanel
    {
        event EventHandler? Changed;

        bool HasErrors { get; }

        void Load(SpecOptions options, IEnumerable<ParamCandidate> candidates, IEnumerable<string> preview);

        void ApplyTo(SpecOptions options);

        void CommitEdits();
    }

    /// <summary>Общее у вкладок «Запас труб» и «Имена труб»: строка параметра, таблица CSV, превью снизу.</summary>
    internal abstract class PipeTablePanel : DockPanel, ISpecTablePanel
    {
        private readonly TextBox _preview;
        private readonly List<ParamOption> _options = new List<ParamOption>();

        protected PipeTablePanel(string fileName, string documentTitle, string help, IReadOnlyList<string> columns, string previewHeader,
            IReadOnlyList<string>? optionalColumns = null)
        {
            Top = new StackPanel { Margin = new Thickness(0, 4, 0, 6) };
            DockPanel.SetDock(Top, Dock.Top);
            Children.Add(Top);

            _preview = new TextBox
            {
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 130,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 6, 0, 0),
            };
            var previewBox = new GroupBox { Header = previewHeader, Content = _preview };
            DockPanel.SetDock(previewBox, Dock.Bottom);
            Children.Add(previewBox);

            Table = new CsvGridPanel(fileName, documentTitle, help, columns, allowColumns: false, optionalColumns);
            Table.Changed += (s, e) => RaiseChanged();
            Children.Add(Table);
        }

        public event EventHandler? Changed;

        protected StackPanel Top { get; }

        protected CsvGridPanel Table { get; }

        protected bool Loading { get; private set; }

        public bool HasErrors
        {
            get
            {
                var issues = new List<ConfigIssue>();
                Parse(Table.Text(), issues);
                return issues.Any(i => i.Severity == Core.Checks.Severity.Error);
            }
        }

        public void CommitEdits() => Table.CommitEdits();

        public void Load(SpecOptions options, IEnumerable<ParamCandidate> candidates, IEnumerable<string> preview)
        {
            Loading = true;
            try
            {
                _options.Clear();
                foreach (ParamCandidate c in candidates)
                {
                    if (_options.Any(o => o.Key.Equals(c.Key))) continue;
                    _options.Add(new ParamOption(c.Key, c.Nested > 0 ? $"{c.Name} ({c.KindText}, {c.DataType})" : $"{c.Name} ({c.KindText}, в модели не найден)"));
                }
                ParamKey? own = Param(options);
                if (own != null && !_options.Any(o => o.Key.Equals(own))) _options.Add(new ParamOption(own, $"{own.Name} ({own.KindText})"));
                _options.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Text, b.Text));
                ParamBox.ItemsSource = _options.ToList();
                ParamBox.SelectedItem = own == null ? null : _options.FirstOrDefault(o => o.Key.Equals(own));
                LoadOwn(options);
                string table = TableText(options);
                Table.Load(table);
                var issues = new List<ConfigIssue>();
                Parse(table, issues);
                Table.ShowIssues(issues);
                List<string> lines = preview.ToList();
                _preview.Text = lines.Count == 0 ? "Нажмите «Обновить»." : string.Join(Environment.NewLine, lines);
                LoadPreview(lines);
            }
            finally
            {
                Loading = false;
            }
        }

        public abstract void ApplyTo(SpecOptions options);

        protected abstract ComboBox ParamBox { get; }

        protected ParamKey? SelectedParam => (ParamBox.SelectedItem as ParamOption)?.Key;

        protected abstract ParamKey? Param(SpecOptions options);

        protected abstract string TableText(SpecOptions options);

        /// <summary>Строки превью по последнему анализу (для своих элементов вкладки).</summary>
        protected virtual void LoadPreview(IReadOnlyList<string> lines)
        {
        }

        protected virtual void LoadOwn(SpecOptions options)
        {
        }

        protected abstract void Parse(string text, List<ConfigIssue> issues);

        protected void RaiseChanged()
        {
            if (Loading) return;
            var issues = new List<ConfigIssue>();
            Parse(Table.Text(), issues);
            Table.ShowIssues(issues);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Вкладка «Настройка» окна «Запас труб»: параметр количества и таблица «Коэффициенты».</summary>
    internal sealed class PipeReservePanel : PipeTablePanel
    {
        private readonly ComboBox _qty;

        public PipeReservePanel(string documentTitle)
            : base("pipe_reserve.csv", documentTitle,
                "Коэффициенты: первая подходящая строка сверху. «Категория» — «Трубы» (жёсткие) или «Изоляция труб» (изоляция на жёстких трубах; "
                + "на фитингах и арматуре не трогается). «Маска типа» — часть имени типа или «Комментариев к типоразмеру» (с * — маска целиком), пусто — любой тип. "
                + "«Системы» — сокращения через запятую (можно с *), пусто — все. «Запас k»: 1,1 = +10 %; пусто — эти элементы не трогать.",
                PipeReserveSettings.Columns, "Системы → количество было → будет (по последнему «Обновить»)")
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            row.Children.Add(new TextBlock { Text = "Количество = длина × k пишется в", Width = 220, VerticalAlignment = VerticalAlignment.Center });
            _qty = new ComboBox { Width = 360, ToolTip = "Обычно ADSK_Количество. Число — метры как есть, длина — длина; единицы проверяются по значениям в модели." };
            _qty.SelectionChanged += (s, e) => RaiseChanged();
            row.Children.Add(_qty);
            Top.Children.Add(row);
            Top.Children.Add(new TextBlock
            {
                Text = "Гибкие трубы (штуки), изоляция фитингов и элементы с «!» в начале наименования не трогаются. Если в модели работает BIM2B — "
                    + "у всех, кто правит трубы, в нём должен стоять тот же запас, иначе при правке он вернёт своё.",
                Foreground = Brushes.DimGray,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        protected override ComboBox ParamBox => _qty;

        protected override ParamKey? Param(SpecOptions options) => options.Reserve.QtyParam;

        protected override string TableText(SpecOptions options) => options.Reserve.Table;

        protected override void Parse(string text, List<ConfigIssue> issues) => PipeReserveSettings.ParseRules(text, issues);

        public override void ApplyTo(SpecOptions options)
        {
            PipeReserveSettings rsv = options.Reserve.Clone();
            rsv.QtyParam = SelectedParam;
            rsv.Table = Table.Text();
            options.Reserve = rsv;
        }
    }

    /// <summary>Вкладка «Настройка» окна «Имена труб»: писать ли, параметр и таблица «Правила».</summary>
    internal sealed class PipeNamesPanel : PipeTablePanel
    {
        private readonly CheckBox _write;
        private readonly ComboBox _name;

        public PipeNamesPanel(string documentTitle)
            : base("pipe_names.csv", documentTitle,
                "Правила: первая подходящая строка сверху. «Маска типа» — часть имени типа или «Комментариев к типоразмеру» (с * — маска целиком). "
                + "«Основа имени» пусто — «Комментарии к типоразмеру» типа трубы. В «Формате имени»: {base} — основа, {dn} — Ду (номинальный диаметр), "
                + "{od} — Dнар, {id} — Dвн, {s} — стенка (Dнар − Dвн)/2. Числа — с запятой, без лишних нулей. Пустой формат — тип не называется.",
                PipeNameSettings.Columns, "Типы труб в модели → правило → имя (по последнему «Обновить»)")
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            _write = new CheckBox
            {
                Content = "Записывать имена труб в этом проекте, параметр",
                Width = 330,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Выключено — только проверка: расхождения в отчёте, модель не меняется. Включайте, когда BIM2B перестанет писать имена труб "
                    + "(или запускайте последним перед выпуском: BIM2B перепишет имя при следующей правке трубы).",
            };
            _write.Click += (s, e) => RaiseChanged();
            _name = new ComboBox { Width = 360 };
            _name.SelectionChanged += (s, e) => RaiseChanged();
            row.Children.Add(_write);
            row.Children.Add(_name);
            Top.Children.Add(row);
        }

        protected override ComboBox ParamBox => _name;

        protected override ParamKey? Param(SpecOptions options) => options.PipeNames.NameParam;

        protected override string TableText(SpecOptions options) => options.PipeNames.Rules;

        protected override void LoadOwn(SpecOptions options) => _write.IsChecked = options.PipeNames.WriteName;

        protected override void Parse(string text, List<ConfigIssue> issues) => PipeNameSettings.ParseRules(text, issues);

        public override void ApplyTo(SpecOptions options)
        {
            PipeNameSettings pn = options.PipeNames.Clone();
            pn.WriteName = _write.IsChecked == true;
            pn.NameParam = SelectedParam;
            pn.Rules = Table.Text();
            options.PipeNames = pn;
        }
    }

    /// <summary>Вкладка «Настройка» окна «Марки и поставщики»: перезапись, параметр наименования и таблица правил.</summary>
    internal sealed class VendorPanel : PipeTablePanel
    {
        private readonly CheckBox _overwrite;
        private readonly ComboBox _name;
        private readonly CheckBox _fill;
        private readonly CheckBox _units;
        private readonly CheckBox _brands;
        private readonly TextBox _emptyMark;
        private readonly TextBox _emptyCode;
        private readonly TextBox _emptyMaker;
        private readonly TextBox _emptyNote;

        public VendorPanel(string documentTitle)
            : base("vendor.csv", documentTitle,
                "Правила: первая подходящая строка сверху. «Маска наименования» — часть наименования элемента или «Семейство : Тип» (с * — маска целиком, "
                + "например «*SML*», «Хомут соединительный*»). Марка, код, завод, единица, примечание в СО — что записать; пустая графа — не трогать. «<пусто>» — очистить графу (даже без галки «Перезаписывать»). Строка без значений — "
                + "исключение (элемент не трогается). Наименования не меняются. Колонка «Примечание» — для себя, в спецификацию не идёт.",
                VendorSettings.Columns, "Правила → сколько элементов; ниже — наименования без правила с пустыми графами (по последнему «Обновить»)", VendorSettings.OptionalColumns)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            row.Children.Add(new TextBlock { Text = "Маску искать в", Width = 110, VerticalAlignment = VerticalAlignment.Center });
            _name = new ComboBox { Width = 360, ToolTip = "Обычно наименование (Р_Наименование или ADSK_Наименование); пустое у экземпляра — берётся у типа." };
            _name.SelectionChanged += (s, e) => RaiseChanged();
            row.Children.Add(_name);
            _overwrite = new CheckBox
            {
                Content = "Перезаписывать заполненные",
                Margin = new Thickness(16, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Выключено — пишутся только пустые: марка из семейства (ADSK_) и ручная правка остаются. Включено — таблица главнее.",
            };
            _overwrite.Click += (s, e) => RaiseChanged();
            row.Children.Add(_overwrite);
            Top.Children.Add(row);

            var fillRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            _fill = Box("Заполнять пустые графы:", "После правил таблицы. Пустое поле справа — графу не заполнять. Масса, количество и единица не угадываются. "
                + "Перед включением просмотрите внизу список «без правила»: заполненная «-» марка больше не видна как пропуск.");
            fillRow.Children.Add(_fill);
            _emptyMark = Field(fillRow, "марка", 60);
            _emptyCode = Field(fillRow, "код", 60);
            _emptyMaker = Field(fillRow, "завод", 90);
            _emptyNote = Field(fillRow, "примечание", 110);
            Top.Children.Add(fillRow);
            var spellRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            _units = Box("Единицы одинаково (м, шт., компл., кг)", "«пог.м», «м.п.», «м.» → «м»; «шт», «Шт.» → «шт.». Меняются и заполненные. Прочие единицы не трогаются.");
            _brands = Box("Завод — только бренд", "«ООО «Ридан»» → «Ридан», «WILO GmbH, Германия» → «WILO». Меняются и заполненные. Одна страна («Россия») остаётся.");
            _brands.Margin = new Thickness(16, 0, 0, 0);
            spellRow.Children.Add(_units);
            spellRow.Children.Add(_brands);
            Top.Children.Add(spellRow);
            Top.Children.Add(new TextBlock
            {
                Text = "Запускайте после «Имён труб»: маска ищется по готовому наименованию. Служебные позиции (_SYS_) не трогаются — их завод задаётся "
                    + "в «Расчётных позициях» (колонка «Завод-изготовитель» таблицы ресурсов).",
                Foreground = Brushes.DimGray,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        private CheckBox Box(string text, string tip)
        {
            var box = new CheckBox { Content = text, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            box.Click += (s, e) => RaiseChanged();
            return box;
        }

        private TextBox Field(WrapPanel row, string label, double width)
        {
            row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            var box = new TextBox { Width = width, VerticalContentAlignment = VerticalAlignment.Center };
            box.TextChanged += (s, e) => RaiseChanged();
            row.Children.Add(box);
            return box;
        }

        protected override ComboBox ParamBox => _name;

        protected override ParamKey? Param(SpecOptions options) => options.Vendor.NameParam;

        protected override string TableText(SpecOptions options) => options.Vendor.Rules;

        protected override void LoadOwn(SpecOptions options)
        {
            VendorSettings vd = options.Vendor;
            _overwrite.IsChecked = vd.Overwrite;
            _fill.IsChecked = vd.FillEmpty;
            _units.IsChecked = vd.FixUnits;
            _brands.IsChecked = vd.CleanMakers;
            _emptyMark.Text = vd.EmptyMark;
            _emptyCode.Text = vd.EmptyCode;
            _emptyMaker.Text = vd.EmptyMaker;
            _emptyNote.Text = vd.EmptyNote;
        }

        protected override void Parse(string text, List<ConfigIssue> issues) => VendorSettings.ParseRules(text, issues);

        public override void ApplyTo(SpecOptions options)
        {
            VendorSettings vd = options.Vendor.Clone();
            vd.Overwrite = _overwrite.IsChecked == true;
            vd.FillEmpty = _fill.IsChecked == true;
            vd.FixUnits = _units.IsChecked == true;
            vd.CleanMakers = _brands.IsChecked == true;
            vd.EmptyMark = _emptyMark.Text.Trim();
            vd.EmptyCode = _emptyCode.Text.Trim();
            vd.EmptyMaker = _emptyMaker.Text.Trim();
            vd.EmptyNote = _emptyNote.Text.Trim();
            vd.NameParam = SelectedParam;
            vd.Rules = Table.Text();
            options.Vendor = vd;
        }
    }

    /// <summary>Вкладка «Настройка» окна «Позиции»: параметр позиции, подномера вложенных, таблица «Спецификации».</summary>
    internal sealed class PositionsPanel : PipeTablePanel
    {
        private readonly RadioButton _sub;
        private readonly RadioButton _flat;
        private readonly TextBox _own;
        private readonly ComboBox _param;
        private readonly WrapPanel _schedules;

        public PositionsPanel(string documentTitle)
            : base("positions.csv", documentTitle,
                "Спецификации: первая подходящая строка сверху. «Спецификация» — часть имени или маска с * («*ниже 0,000*»), «*» — все остальные, где бы ни стояла. "
                + "«Нумерация»: «с 1» — свои номера 1, 2, 3… по порядку строк; «том ВК1» — сквозная: все спецификации этого тома подряд, в порядке строк таблицы (под одной маской — сначала «ниже», потом «выше»); "
                + "«не трогать» — номера не меняются. Смотрятся только оформленные "
                + "(«ADSK_Назначение вида» = «Оформленные спецификации» или созданные кнопкой). «Примечание» — для себя.",
                PositionSettings.Columns, "Спецификации → строк, номера, сколько изменится (по последнему «Обновить»)")
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            row.Children.Add(new TextBlock { Text = "Номер пишется в", Width = 110, VerticalAlignment = VerticalAlignment.Center });
            _param = new ComboBox { Width = 360, ToolTip = "Тот же параметр, что в графе «Позиция» спецификаций. Спецификация с другим параметром в графе не нумеруется." };
            _param.SelectionChanged += (s, e) => RaiseChanged();
            row.Children.Add(_param);
            Top.Children.Add(row);
            var modes = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            modes.Children.Add(new TextBlock { Text = "Вложенные детали", Width = 110, VerticalAlignment = VerticalAlignment.Center });
            _sub = new RadioButton
            {
                Content = "Позиции вложенных через точку",
                GroupName = "vkPositionsNested",
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Фланцы и шпильки затвора, начинка шкафа встают сразу под родителем, какой бы ни была категория: 39, 39.1, 39.2… "
                    + "Порядок держит скрытая графа «Р_Ключ позиции» (плагин добавляет её сам вторым ключом сортировки).",
            };
            _flat = new RadioButton
            {
                Content = "Позиции вложенных по порядку",
                GroupName = "vkPositionsNested",
                Margin = new Thickness(16, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Детали стоят там, куда их ставит сортировка (по категории), и получают свой номер подряд.",
            };
            _sub.Click += (s, e) => RaiseChanged();
            _flat.Click += (s, e) => RaiseChanged();
            modes.Children.Add(_sub);
            modes.Children.Add(_flat);
            Top.Children.Add(modes);
            var ownRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            ownRow.Children.Add(new TextBlock { Text = "Со своим номером", Width = 110, VerticalAlignment = VerticalAlignment.Center });
            _own = new TextBox
            {
                Width = 360,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Для режима «через точку»: вложенные детали, которым подномер не нужен, — части наименования или маски через «;», "
                    + "например «Направляющая; Хомут червячный». Остальные (начинка шкафа, крепёж фланцев) остаются под родителем.",
            };
            _own.TextChanged += (s, e) => RaiseChanged();
            ownRow.Children.Add(_own);
            Top.Children.Add(ownRow);
            var pick = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var pickLabel = new TextBlock { Text = "Нумеровать", Width = 110, VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(pickLabel, Dock.Left);
            pick.Children.Add(pickLabel);
            _schedules = new WrapPanel();
            _schedules.Children.Add(new TextBlock { Text = "оформленные спецификации появятся после «Обновить»", Foreground = Brushes.DimGray });
            pick.Children.Add(_schedules);
            Top.Children.Add(pick);
            Top.Children.Add(new TextBlock
            {
                Text = "Запускайте последней, перед выпуском. Номера идут сверху вниз так, как строки стоят в таблице Revit; строки «!…» и без наименования номер не занимают. "
                    + "Элемент в двух нумеруемых спецификациях получит два разных номера — это ошибка в отчёте, такую спецификацию поставьте «не трогать».",
                Foreground = Brushes.DimGray,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        protected override ComboBox ParamBox => _param;

        protected override ParamKey? Param(SpecOptions options) => options.Positions.PosParam;

        protected override string TableText(SpecOptions options) => options.Positions.Rules;

        /// <summary>Галки оформленных спецификаций: снятая — строка «имя;не трогать» в таблице (и наоборот). Затем «Обновить».</summary>
        protected override void LoadPreview(IReadOnlyList<string> lines)
        {
            _schedules.Children.Clear();
            foreach (string line in lines)
            {
                if (!line.StartsWith("«", StringComparison.Ordinal)) continue;
                int end = line.IndexOf("»:", StringComparison.Ordinal);
                if (end < 1) continue;
                string name = line.Substring(1, end - 1);
                var box = new CheckBox
                {
                    Content = ReportWindow.Caption(name),
                    IsChecked = line.IndexOf("не трогается", end, StringComparison.Ordinal) < 0 && line.IndexOf("нет графы позиции", end, StringComparison.Ordinal) < 0,
                    Margin = new Thickness(0, 0, 16, 2),
                    ToolTip = "Снята — спецификация «не трогать» (строка в таблице ниже). После галки нажмите «Обновить».",
                };
                box.Click += (s, e) =>
                {
                    Table.CommitEdits();
                    Table.Load(PositionSettings.Toggle(Table.Text(), name, box.IsChecked == true));
                    RaiseChanged();
                };
                _schedules.Children.Add(box);
            }
            if (_schedules.Children.Count == 0) _schedules.Children.Add(new TextBlock { Text = "оформленных спецификаций нет", Foreground = Brushes.DimGray });
        }

        protected override void LoadOwn(SpecOptions options)
        {
            _sub.IsChecked = options.Positions.SubNumbers;
            _flat.IsChecked = !options.Positions.SubNumbers;
            _own.Text = options.Positions.OwnNumberDetails;
        }

        protected override void Parse(string text, List<ConfigIssue> issues) => PositionSettings.ParseRules(text, issues);

        public override void ApplyTo(SpecOptions options)
        {
            PositionSettings ps = options.Positions.Clone();
            ps.SubNumbers = _sub.IsChecked == true;
            ps.OwnNumberDetails = _own.Text.Trim();
            ps.PosParam = SelectedParam;
            ps.Rules = Table.Text();
            options.Positions = ps;
        }
    }
}
