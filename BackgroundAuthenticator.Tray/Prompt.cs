namespace BackgroundAuthenticator.Tray;

internal static class Prompt
{
    public static string? ShowDialog(string text, string caption, string defaultValue = "")
    {
        using var prompt = new Form
        {
            Width = 620,
            Height = 180,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            Text = caption,
            StartPosition = FormStartPosition.CenterScreen,
            MaximizeBox = false,
            MinimizeBox = false
        };

        var textLabel = new Label
        {
            Left = 16,
            Top = 16,
            Width = 570,
            Text = text
        };

        var inputBox = new TextBox
        {
            Left = 16,
            Top = 45,
            Width = 570,
            Text = defaultValue
        };

        var okButton = new Button
        {
            Text = "Save",
            Left = 430,
            Width = 75,
            Top = 85,
            DialogResult = DialogResult.OK
        };

        var cancelButton = new Button
        {
            Text = "Cancel",
            Left = 511,
            Width = 75,
            Top = 85,
            DialogResult = DialogResult.Cancel
        };

        prompt.Controls.Add(textLabel);
        prompt.Controls.Add(inputBox);
        prompt.Controls.Add(okButton);
        prompt.Controls.Add(cancelButton);
        prompt.AcceptButton = okButton;
        prompt.CancelButton = cancelButton;

        return prompt.ShowDialog() == DialogResult.OK ? inputBox.Text.Trim() : null;
    }
}
