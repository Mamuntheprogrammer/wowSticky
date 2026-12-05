// The project enables both WPF and Windows Forms, so two KeyEventArgs, Timer,
// ButtonBase, TextBoxBase, ComboBox and MenuItem types are in scope. These
// aliases pick the WPF/threading ones used by the app; WinForms is referenced
// through the WinForms alias in App.xaml.cs.
global using System.IO;
global using KeyEventArgs = System.Windows.Input.KeyEventArgs;
global using Timer = System.Threading.Timer;
global using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
global using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;
global using ComboBox = System.Windows.Controls.ComboBox;
global using MenuItem = System.Windows.Controls.MenuItem;
