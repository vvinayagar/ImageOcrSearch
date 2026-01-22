using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using WinBitmapDecoder = Windows.Graphics.Imaging.BitmapDecoder;
using Windows.Media.Ocr;
using Windows.Storage;

namespace ImageOcrSearch;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly HashSet<string> ignoredPaths = new(StringComparer.OrdinalIgnoreCase);
    private string? selectedFolder;
    private string? searchQuery;
    private ImageItem? selectedResult;
    private ImageItem? selectedIgnored;
    private string? previewTitle;
    private string? statusText;
    private string? countText;
    private bool isSearching;

    public MainWindow()
    {
        InitializeComponent();
        Results = new ObservableCollection<ImageItem>();
        Ignored = new ObservableCollection<ImageItem>();
        Results.CollectionChanged += (_, _) => UpdateCounts();
        Ignored.CollectionChanged += (_, _) => UpdateCounts();
        StatusText = "Ready.";
        UpdateCounts();
        DataContext = this;
        Logger.Log("Main window initialized.");
    }

    public ObservableCollection<ImageItem> Results { get; }

    public ObservableCollection<ImageItem> Ignored { get; }

    public string? SelectedFolder
    {
        get => selectedFolder;
        set => SetField(ref selectedFolder, value);
    }

    public string? SearchQuery
    {
        get => searchQuery;
        set => SetField(ref searchQuery, value);
    }

    public ImageItem? SelectedResult
    {
        get => selectedResult;
        set
        {
            if (SetField(ref selectedResult, value))
            {
                if (value != null)
                {
                    SelectedIgnored = null;
                    UpdatePreview(value.Path, "Result");
                }
            }
        }
    }

    public ImageItem? SelectedIgnored
    {
        get => selectedIgnored;
        set
        {
            if (SetField(ref selectedIgnored, value))
            {
                if (value != null)
                {
                    SelectedResult = null;
                    UpdatePreview(value.Path, "Ignored");
                }
            }
        }
    }

    public string? PreviewTitle
    {
        get => previewTitle;
        set => SetField(ref previewTitle, value);
    }

    public string? StatusText
    {
        get => statusText;
        set => SetField(ref statusText, value);
    }

    public string? CountText
    {
        get => countText;
        set => SetField(ref countText, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        Logger.Log("Browse folder clicked.");
        using var dialog = new FolderBrowserDialog
        {
            Description = "Select a folder with images",
            UseDescriptionForTitle = true,
            SelectedPath = SelectedFolder ?? string.Empty,
            ShowNewFolderButton = false
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            SelectedFolder = dialog.SelectedPath;
            Logger.Log($"Folder selected: {SelectedFolder}");
        }
    }

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        if (isSearching)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedFolder) || !Directory.Exists(SelectedFolder))
        {
            StatusText = "Select a valid folder to search.";
            Logger.Log("Search blocked: invalid folder.");
            return;
        }

        var terms = ParseTerms(SearchQuery);
        if (terms.Count == 0)
        {
            StatusText = "Enter one or more search words.";
            Logger.Log("Search blocked: empty query.");
            return;
        }

        isSearching = true;
        Results.Clear();
        SelectedResult = null;
        PreviewImage.Source = null;
        PreviewTitle = null;
        StatusText = "Searching...";
        Logger.Log($"Search started. Folder: {SelectedFolder}. Terms: {string.Join(", ", terms)}");

        try
        {
            var files = Directory.EnumerateFiles(SelectedFolder, "*", SearchOption.AllDirectories)
                .Where(IsSupportedImage)
                .ToList();

            StatusText = $"Scanning {files.Count} image(s)...";

            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
            {
                StatusText = "OCR engine unavailable.";
                Logger.Log("Search failed: OCR engine unavailable.");
                return;
            }

            foreach (var path in files)
            {
                if (ignoredPaths.Contains(path))
                {
                    continue;
                }

                bool match = false;
                try
                {
                    match = await ImageContainsTermsAsync(path, terms, engine);
                }
                catch (Exception ex)
                {
                    StatusText = $"Skipped {Path.GetFileName(path)}: {ex.Message}";
                    Logger.LogException($"OCR failed for {path}", ex);
                }

                if (match)
                {
                    Results.Add(new ImageItem(path));
                }
            }

            StatusText = "Search complete.";
            Logger.Log($"Search complete. Matches: {Results.Count}.");
        }
        finally
        {
            isSearching = false;
        }
    }

    private void IgnoreSelected_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedResult == null)
        {
            return;
        }

        ignoredPaths.Add(SelectedResult.Path);
        Ignored.Add(SelectedResult);
        Logger.Log($"Ignored: {SelectedResult.Path}");
        Results.Remove(SelectedResult);
        SelectedResult = null;
        PreviewImage.Source = null;
        PreviewTitle = null;
    }

    private void UnignoreSelected_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedIgnored == null)
        {
            return;
        }

        ignoredPaths.Remove(SelectedIgnored.Path);
        Logger.Log($"Unignored: {SelectedIgnored.Path}");
        Ignored.Remove(SelectedIgnored);
        SelectedIgnored = null;
        PreviewImage.Source = null;
        PreviewTitle = null;
    }

    private static bool IsSupportedImage(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".tif", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".tiff", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".gif", StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> ParseTerms(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<string>();
        }

        return query
            .Split(new[] { ' ', ',', ';', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(term => term.Trim())
            .Where(term => term.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<bool> ImageContainsTermsAsync(string path, IReadOnlyList<string> terms, OcrEngine engine)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenAsync(FileAccessMode.Read);
        var decoder = await WinBitmapDecoder.CreateAsync(stream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync();

        SoftwareBitmap bitmap = softwareBitmap;
        if (softwareBitmap.BitmapPixelFormat != BitmapPixelFormat.Gray8 &&
            softwareBitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8)
        {
            bitmap = SoftwareBitmap.Convert(softwareBitmap, BitmapPixelFormat.Gray8);
        }

        var result = await engine.RecognizeAsync(bitmap);
        if (!ReferenceEquals(bitmap, softwareBitmap))
        {
            bitmap.Dispose();
        }

        var text = result.Text ?? string.Empty;

        foreach (var term in terms)
        {
            if (!text.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private void UpdatePreview(string path, string groupLabel)
    {
        if (!File.Exists(path))
        {
            PreviewImage.Source = null;
            PreviewTitle = "File not found.";
            Logger.Log($"Preview failed: file not found {path}");
            return;
        }

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(path);
        bitmap.EndInit();
        bitmap.Freeze();

        PreviewImage.Source = bitmap;
        PreviewTitle = $"{groupLabel}: {Path.GetFileName(path)}";
        Logger.Log($"Preview loaded: {path}");
    }

    private void UpdateCounts()
    {
        CountText = $"Results: {Results.Count} | Ignored: {Ignored.Count}";
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

public sealed class ImageItem
{
    public ImageItem(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
    }

    public string Path { get; }

    public string Name { get; }
}
