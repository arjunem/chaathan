using System.Windows;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>Asks for the name the dashboard greets with ("Good evening, …").</summary>
public partial class NameWindow : Window
{
    public NameWindow(string name)
    {
        InitializeComponent();
        NameBox.Text = name;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>The tidied name, once Save was clicked.</summary>
    public string ChosenName { get; private set; } = "";

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        ChosenName = WidgetCatalog.CleanName(NameBox.Text);
        DialogResult = true;
    }
}
