using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using SyncCity.ViewModels;

namespace SyncCity.Views;

public partial class TerminalWindow : Window
{
    private int _inputStartIndex = 0;

    public TerminalWindow()
    {
        InitializeComponent();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is TermiCoreViewModel vm)
        {
            vm.TerminalOutputRequested -= AppendRansomwareOutput;
            vm.TerminalOutputRequested += AppendRansomwareOutput;
        }
    }

    private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            InlineTerminal.Focus();
        }
    }

    private void InlineTerminal_Loaded(object sender, RoutedEventArgs e)
    {
        // Only initialize text if it's completely empty
        if (InlineTerminal.Text.Length == 0)
        {
            InlineTerminal.Text = "TermiCore v1.0.4 - RedHat Kernel Emulation\nType 'help' for a list of available commands.\n\n";
            AppendPrompt();
        }
        else
        {
            ScrollAndFocus();
        }
    }

    private void AppendRansomwareOutput(string output)
    {
        InlineTerminal.AppendText("\n" + output);
        ScrollAndFocus();
    }

    private void SyncTerminalToViewModel()
    {
        if (DataContext is TermiCoreViewModel vm)
        {
            vm.TerminalText = InlineTerminal.Text;
        }
    }

    private void AppendPrompt()
    {
        if (DataContext is TermiCoreViewModel vm)
        {
            if (InlineTerminal.Text.Length > 0 && !InlineTerminal.Text.EndsWith("\n"))
            {
                InlineTerminal.AppendText("\n");
            }
            InlineTerminal.AppendText(vm.GetPrompt());
            _inputStartIndex = InlineTerminal.Text.Length;
            ScrollAndFocus();
        }
    }

    private void ScrollAndFocus()
    {
        InlineTerminal.CaretIndex = InlineTerminal.Text.Length;
        InlineTerminal.ScrollToEnd();
        InlineTerminal.Focus();
    }

    private void InlineTerminal_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not TermiCoreViewModel vm) return;

        // Allow Ctrl+C and Ctrl+V to pass through natively
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (e.Key == Key.C || e.Key == Key.V)
                return; // Let WPF handle clipboard natively
        }

        int caret = InlineTerminal.CaretIndex;
        int selectionStart = InlineTerminal.SelectionStart;

        // Prevent selection from overlapping into read-only text
        if (selectionStart < _inputStartIndex && InlineTerminal.SelectionLength > 0)
        {
            // If they try to delete/type over a selection that touches read-only text
            if (e.Key == Key.Back || e.Key == Key.Delete || IsTypingKey(e.Key))
            {
                e.Handled = true;
                ScrollAndFocus();
                return;
            }
        }

        switch (e.Key)
        {
            case Key.Back:
            case Key.Left:
                if (caret <= _inputStartIndex) e.Handled = true;
                break;
            case Key.Home:
                InlineTerminal.CaretIndex = _inputStartIndex;
                e.Handled = true;
                break;
            case Key.Enter:
                e.Handled = true;
                string command = InlineTerminal.Text.Substring(_inputStartIndex).Trim();
                
                string output = vm.ExecuteTerminalCommand(command);

                if (output == "CLEAR")
                {
                    InlineTerminal.Text = "";
                }
                else if (!string.IsNullOrEmpty(output))
                {
                    InlineTerminal.AppendText("\n" + output);
                }

                AppendPrompt();
                SyncTerminalToViewModel();
                break;
            case Key.Up:
                e.Handled = true;
                var prevCmd = vm.NavigateHistory(-1);
                if (prevCmd != null) ReplaceCurrentInput(prevCmd);
                break;
            case Key.Down:
                e.Handled = true;
                var nextCmd = vm.NavigateHistory(1);
                if (nextCmd != null) ReplaceCurrentInput(nextCmd);
                break;
        }
    }

    private void ReplaceCurrentInput(string text)
    {
        // Replace everything after _inputStartIndex with the history command
        InlineTerminal.Text = InlineTerminal.Text.Substring(0, _inputStartIndex) + text;
        InlineTerminal.CaretIndex = InlineTerminal.Text.Length;
    }

    private void InlineTerminal_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            string pastedText = (string)e.DataObject.GetData(DataFormats.UnicodeText);
            pastedText = Regex.Replace(pastedText, @"\r\n?|\n", " ");

            if (InlineTerminal.CaretIndex >= _inputStartIndex)
            {
                var dataObject = new DataObject();
                dataObject.SetData(DataFormats.UnicodeText, pastedText);
                e.DataObject = dataObject;
                e.FormatToApply = DataFormats.UnicodeText;
            }
            else
            {
                e.CancelCommand();
                ScrollAndFocus();
            }
        }
        else if (e.DataObject.GetDataPresent(DataFormats.Text))
        {
            string pastedText = (string)e.DataObject.GetData(DataFormats.Text);
            pastedText = Regex.Replace(pastedText, @"\r\n?|\n", " ");

            if (InlineTerminal.CaretIndex >= _inputStartIndex)
            {
                var dataObject = new DataObject();
                dataObject.SetData(DataFormats.Text, pastedText);
                e.DataObject = dataObject;
                e.FormatToApply = DataFormats.Text;
            }
            else
            {
                e.CancelCommand();
                ScrollAndFocus();
            }
        }
        else
        {
            e.CancelCommand();
        }
    }

    private bool IsTypingKey(Key key)
    {
        return (key >= Key.A && key <= Key.Z) || 
               (key >= Key.D0 && key <= Key.D9) || 
               (key >= Key.NumPad0 && key <= Key.NumPad9) || 
               key == Key.Space || 
               key == Key.OemPeriod || 
               key == Key.OemComma || 
               key == Key.OemQuestion || 
               key == Key.OemQuotes || 
               key == Key.OemMinus || 
               key == Key.OemPlus;
    }
}
