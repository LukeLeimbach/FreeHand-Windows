using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Freehand.Windows.Core;
using Microsoft.Win32;

namespace Freehand.Windows;

public partial class MainWindow : Window
{
    readonly IHarness harness = new NativeHarness();
    readonly ConversationStore store = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Freehand.Windows"));
    readonly ObservableCollection<Conversation> chats = [];
    readonly Dictionary<Guid, string> drafts = [];
    Conversation current = new();
    bool busy;
    int missingChanges;

    public MainWindow()
    {
        InitializeComponent();
        try { foreach (var chat in store.Load()) chats.Add(chat); }
        catch (Exception e) { Alert("Could not read local history. " + e.Message); }
        Chats.ItemsSource = chats;
        ShowChat(current);
        Loaded += async (_, _) => { Input.Focus(); await CheckForUpdates(); };
    }

    void ShowChat(Conversation chat)
    {
        drafts[current.Id] = Input.Text;
        current = chat;
        Input.Text = drafts.GetValueOrDefault(chat.Id, "");
        bool empty = chat.Messages.Count == 0;
        Welcome.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Log.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        LowerSpace.Height = empty ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Messages.ItemsSource = chat.Messages;
        Heading.Text = chat.Title;
        Crumb.Text = chat.Folder ?? "No project";
        ContextLabel.Text = chat.Folder == null ? "Conversation" : Path.GetFileName(chat.Folder);
        Project.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = "Enter to send  ·  Shift+Enter for a new line";
        Log.ScrollToEnd();
        UpdateControls();
    }

    void UpdateControls()
    {
        Placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Send.IsEnabled = !busy && !string.IsNullOrWhiteSpace(Input.Text);
        Chats.IsEnabled = NewButton.IsEnabled = Project.IsEnabled = !busy;
        Update.IsEnabled = !busy;
        Input.IsReadOnly = busy;
    }

    void NewChat(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        Chats.SelectedItem = null;
        ShowChat(new Conversation());
        Input.Focus();
    }

    void SelectChat(object sender, SelectionChangedEventArgs e)
    {
        if (Chats.SelectedItem is Conversation chat) ShowChat(chat);
    }

    void PickFolder(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Choose a folder for this conversation" };
        if (picker.ShowDialog(this) == true) { current.Folder = picker.FolderName; ShowChat(current); }
    }

    async void Submit(object sender, RoutedEventArgs e)
    {
        string prompt = Input.Text.Trim();
        if (busy || prompt.Length == 0) return;
        if (current.SessionId != null && !current.NativeSession)
        {
            Alert("This transcript belongs to the earlier WSL backend. Start a new conversation to use Windows.");
            return;
        }
        busy = true;
        Input.Clear();
        current.Messages.Add(new Message("You", prompt));
        if (!chats.Contains(current)) chats.Insert(0, current);
        Chats.SelectedItem = current;
        ShowChat(current);
        Status.Text = "Freehand is working…";
        try
        {
            store.Save(current);
            string folder = store.Workspace(current);
            if (current.Folder == null) Directory.CreateDirectory(folder);
            var reply = await harness.SendAsync(folder, current.SessionId, prompt);
            current.NativeSession = true;
            current.SessionId = reply.SessionId ?? current.SessionId;
            current.Messages.Add(new Message("Freehand", reply.Text));
            Status.Text = "Ready";
        }
        catch (Exception ex)
        {
            current.Messages.Add(new Message("Could not complete this turn", ex.Message));
            Status.Text = "See Harness setup, then send again.";
            Input.Text = prompt;
        }
        finally
        {
            try { store.Save(current); } catch (Exception ex) { Alert("History was not saved. " + ex.Message); }
            busy = false;
            UpdateControls();
            Log.UpdateLayout();
            Log.ScrollToEnd();
            Input.Focus();
        }
    }

    async Task CheckForUpdates()
    {
        Update.Content = "Checking for updates…";
        Update.ToolTip = null;
        Update.IsEnabled = false;
        try
        {
            missingChanges = await Updater.MissingChanges();
            Update.Content = missingChanges == 0 ? "Up to date" : $"Update available ({missingChanges} new)";
        }
        catch (Exception e)
        {
            missingChanges = 0;
            Update.Content = "Could not check for updates";
            Update.ToolTip = e.Message;
        }
        Update.IsEnabled = !busy;
    }

    async void UpdateApp(object sender, RoutedEventArgs e)
    {
        if (missingChanges == 0) { await CheckForUpdates(); return; }
        if (MessageBox.Show(this, "Freehand will close, update and open again. The new version is tested first; " +
            "if anything fails, you keep this one.", "Update Freehand", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        try { Updater.Start(); }
        catch (Exception ex) { Alert("Could not start the update. " + ex.Message); return; }
        Close();
    }

    void InputChanged(object sender, TextChangedEventArgs e) { if (IsLoaded) UpdateControls(); }
    void InputKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        Submit(sender, e);
    }

    void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.N || Keyboard.Modifiers != ModifierKeys.Control) return;
        NewChat(sender, e);
        e.Handled = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (busy) e.Cancel = MessageBox.Show(this,
            "A turn is running. Closing the window may leave it running without saving the reply. Close anyway?",
            "Freehand", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes;
        base.OnClosing(e);
    }

    void Alert(string message) => MessageBox.Show(this, message, "Freehand", MessageBoxButton.OK);
    void Setup(object sender, RoutedEventArgs e) => Alert(
        "Open PowerShell and run freehand login. Check the Windows CLI with freehand --version. " +
        "The app uses that account; it never asks for an API key.\n\n" +
        "Without a project, each conversation gets a separate local folder. " +
        "Choose a folder to let Freehand work there with your permissions. This is not a sandbox.");
}
