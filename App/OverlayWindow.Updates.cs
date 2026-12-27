using System.Windows;

namespace B3RHub;

internal enum UpdateStep
{
	Available,
	Busy,
	Failed
}

public partial class OverlayWindow
{
	internal void ShowUpdate(string text, UpdateStep step)
	{
		UpdateText.Text = text;
		UpdateButtons.Visibility = VisibleIf(step != UpdateStep.Busy);
		UpdateNow.Content = step == UpdateStep.Failed ? "Try again" : "Update";
		UpdatePage.Content = step == UpdateStep.Failed ? "Download page" : "What's new";
		UpdateBar.Visibility = Visibility.Visible;
	}

	private void UpdateNow_Click(object sender, RoutedEventArgs e)
	{
		_main.InstallUpdate();
	}

	private void UpdatePage_Click(object sender, RoutedEventArgs e)
	{
		_main.OpenReleasePage();
	}

	private void UpdateLater_Click(object sender, RoutedEventArgs e)
	{
		UpdateBar.Visibility = Visibility.Collapsed;
	}
}
