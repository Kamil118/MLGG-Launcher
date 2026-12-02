using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.DirectoryServices.ActiveDirectory;
using System.IO;
using System.IO.Compression;
using System.Linq.Expressions;
using System.Net.Http;
using System.Security.Policy;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.TextFormatting;
using System.Windows.Navigation;
using System.Windows.Shapes;
using static System.Net.WebRequestMethods;

using File = System.IO.File;

namespace MLGG_Launcher
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly string defaultPath = "./game";
        private readonly string configFile = "./mlggconfig.conf";
        private string exec_name = "muv_luv_girlsgardenx_cl.exe";

        private string store_url = "https://www.ero-labs.com/en/game/muv-luv-girls-garden-x";

        FileStream? fileDownloadStream;

        static readonly Dictionary<mainButtonAction, string> mainButtonLabel = new()
        {
            [mainButtonAction.install] = "Install",

            [mainButtonAction.update] = "Update",
            [mainButtonAction.checking] = "Checking For Updates... (Click to play anyway)",
            [mainButtonAction.run] = "Launch",
            [mainButtonAction.downloading] = "Downloading..."

        };

        private string gamePath = string.Empty;
        private string lastVersion = string.Empty;

        private volatile string downloadURL = string.Empty;

        private string expectedExecutableLocation = string.Empty;
        private bool InstallInitialized = false;

        System.Threading.Mutex isCheckInProgress = new Mutex();
        System.Threading.Mutex isDownloadInProgress = new Mutex();

        bool downloadCancelToken = false;

        enum mainButtonAction
        {
            install,
            update,

            checking,
            run,

            downloading
        }

        mainButtonAction currentMainAction = mainButtonAction.checking;

        
        public MainWindow()
        {
            InitializeComponent();
            initConfig();
            
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            if (!InstallInitialized)
            {
                setMainAction(mainButtonAction.install);
            }
            else
            {
                checkForUpdates();
            }
        }
        private void showError(string message)
        {
            MessageBox.Show(message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void saveCurrentConfigFile()
        {
            try
            {
                using TextWriter w = new StreamWriter(configFile);
                w.Write($"gamePath={gamePath}\n");
                w.Write($"lastVersion={lastVersion}\n");

            }
            catch (IOException ex){
                showError(ex.Message);
            }
        }

        private void initConfig()
        {
            if (File.Exists(configFile))
            {
                try
                {
                    using StreamReader r = new StreamReader(configFile);
                    string config = r.ReadToEnd();
                    r.Close();

                    var match = Regex.Match(config, "^gamePath=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        gamePath = match.Groups[1].Value.Trim();
                    }
                    else
                    {
                        gamePath = defaultPath;
                    }

                    match = Regex.Match(config, "^lastVersion=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        lastVersion = match.Groups[1].Value.Trim();
                    }
                    else
                    {
                        lastVersion = "unknown";
                    }

                    match = Regex.Match(config, "^storeURL=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        store_url = match.Groups[1].Value.Trim();
                    }

                    match = Regex.Match(config, "^execName=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        exec_name = match.Groups[1].Value.Trim();
                    }

                    if (lastVersion != "unknown" && lastVersion != "none")
                    {
                        generateExpectedExecutableLocation();
                        if (expectedExecutableLocation != string.Empty && File.Exists(expectedExecutableLocation))
                        {
                            InstallInitialized = true;
                        }
                    }
                    saveCurrentConfigFile();
                }
                catch (Exception ex)
                {
                    showError(ex.Message);
                    gamePath = defaultPath;
                    generateExpectedExecutableLocation();
                    if (expectedExecutableLocation != string.Empty && File.Exists(expectedExecutableLocation))
                    {
                        InstallInitialized = true;
                    }
                    lastVersion = "unknown";
                }
            }
            else
            {
                gamePath = defaultPath;
                lastVersion = "none";
                generateExpectedExecutableLocation();
                if (expectedExecutableLocation != string.Empty && File.Exists(expectedExecutableLocation))
                {
                    InstallInitialized = true;
                    lastVersion = "unknown";
                }
                saveCurrentConfigFile();
            }

        }

        void setMainAction(mainButtonAction ac)
        {
            currentMainAction = ac;
            try
            {
                MainActionButton.Dispatcher.Invoke(() => MainActionButton.Content = mainButtonLabel[ac]);
            }
            catch (KeyNotFoundException)
            {
                MainActionButton.Dispatcher.Invoke(() => MainActionButton.Content = $"No label for {ac.ToString()}");

            }
        }

        private async void checkForUpdates()
        {
            bool acquired = false;
            try
            {
                // Try to acquire immediately without blocking (timeout = 0)
                acquired = isCheckInProgress.WaitOne(TimeSpan.Zero);
            }
            catch (AbandonedMutexException)
            {
                // Another thread/process crashed while holding the mutex.
                // The current thread now owns it.
                acquired = true;
            }

            if (!acquired)
            {
                return;
            }


            try
            {
                setMainAction(mainButtonAction.checking);

                var env = await CoreWebView2Environment.CreateAsync(null, System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MyWpfApp_WebView2"));

                // 2. Attach the controller to your main WPF window's handle, but keep it invisible
                IntPtr hwnd = new WindowInteropHelper(Application.Current.MainWindow).Handle;
                var controller = await env.CreateCoreWebView2ControllerAsync(hwnd);
                controller.IsVisible = true;

                try
                {
                    var webView = controller.CoreWebView2;
                    webView.IsMuted = true;

                    // 3. Navigate and wait for initial load
                    var navTcs = new TaskCompletionSource<bool>();
                    webView.NavigationCompleted += (s, e) => navTcs.TrySetResult(e.IsSuccess);
                    webView.Navigate(store_url);

                    bool success = await navTcs.Task;
                    if (!success)
                    {
                        showError("Couldn't load store page in the background. Restart the launcher to try again.");
                        setMainAction(mainButtonAction.run);

                        isCheckInProgress.ReleaseMutex();
                        return;
                    }

                    downloadURL = await WaitForElementTextAsync(webView, 10000);

                    if(System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath) != lastVersion)
                    {
                        setMainAction(mainButtonAction.update);
                    }
                    else
                    {
                        setMainAction(mainButtonAction.run);
                    }
                    isCheckInProgress.ReleaseMutex();
                    return;
                }
                finally
                {
                    controller.Close();
                }
            }catch (Exception ex)
            {
                showError("Checking for updates failed/\n. Restart the launcher to try again.\n" + ex.Message);
                setMainAction(mainButtonAction.run);
            }
            isCheckInProgress.ReleaseMutex();
        }

        private async Task<string> WaitForElementTextAsync(CoreWebView2 webView, int timeoutMs)
        {
            var start = DateTime.UtcNow;
            string script = "document.querySelector('a[href*=\".zip\" i]')?.href || ''";

            while ((DateTime.UtcNow - start).TotalMilliseconds < timeoutMs)
            {
                string jsn= await webView.ExecuteScriptAsync(script);
                var text = JsonSerializer.Deserialize<string>(jsn);

                if (!string.IsNullOrWhiteSpace(text))
                    return text.Trim();

                await Task.Delay(250);
            }

            throw new TimeoutException($"Timed out waiting for download link to render.");
        }

        private async void installTargetVersion()
        {
            setMainAction(mainButtonAction.downloading);
            Directory.CreateDirectory(gamePath);
            string downloadLink = downloadURL;
            //rootGrid.RowDefinitions[2].Height = new GridLength(20);
            using var httpClient = new HttpClient();
            using Stream cs = await httpClient.GetStreamAsync(downloadLink);

            using HttpResponseMessage response = await httpClient.GetAsync(
                downloadLink,
                HttpCompletionOption.ResponseHeadersRead);

            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;

            using Stream contentStream = await response.Content.ReadAsStreamAsync();
            if(fileDownloadStream != null)
            {
                fileDownloadStream.Close();
            }
            fileDownloadStream = new FileStream(
                App.TMP_FILE_NAME,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true);

            var buffer = new byte[81920];
            long totalBytesRead = 0;
            int bytesRead;

            while ((bytesRead = await contentStream.ReadAsync(buffer)) > 0)
            {
                
                if(downloadCancelToken == true)
                { return; }
                await fileDownloadStream.WriteAsync(buffer.AsMemory(0, bytesRead));
                totalBytesRead += bytesRead;

                if (totalBytes.HasValue && totalBytes.Value > 0)
                {
                    double percentage = (double)totalBytesRead / totalBytes.Value * 100;
                    downloadProgress.Dispatcher.Invoke(() => downloadProgress.Value = percentage);
                }
                else
                {
                    // Server didn't provide Content-Length (e.g., chunked transfer encoding)
                    downloadProgress.Dispatcher.Invoke(() => downloadProgress.Value = 0);
                }
            }

            fileDownloadStream.Close();

            ZipFile.ExtractToDirectory(App.TMP_FILE_NAME, gamePath, overwriteFiles: true);
            File.Delete(App.TMP_FILE_NAME);
            lastVersion = System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath);
            saveCurrentConfigFile();
            setMainAction(mainButtonAction.run);
            isDownloadInProgress.ReleaseMutex();
        }

        void startTheGame()
        {
            generateExpectedExecutableLocation();
            if(File.Exists(expectedExecutableLocation))
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = expectedExecutableLocation,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(expectedExecutableLocation),
                    UseShellExecute = true
                };
                Process.Start(startInfo);
                Application.Current.Shutdown();
            }
        }

        void updateTheGame()
        {
            //todo: cleanup
            updateTheGameTask();
        }

        //it's not a task anymore, I know
        async void updateTheGameTask()
            {
            //wait until update check finishes
            bool acquired;
            try
            {
                // Try to acquire immediately without blocking (timeout = 0)
                acquired = isDownloadInProgress.WaitOne(TimeSpan.Zero);
            }
            catch (AbandonedMutexException)
            {
                // Another thread/process crashed while holding the mutex.
                // The current thread now owns it.
                acquired = true;
            }

            if (!acquired)
            {
                return;
            }

            checkIfGameIsRunningAndClose();
            var start = DateTime.Now;
                while(downloadURL == String.Empty)
                    {
                        await Task.Delay(100);
                        if(DateTime.Now >=  start + TimeSpan.FromSeconds(10))
                        {
                    showError("Failed to fetch update url");
                    return;
                        }
                    }

                //wait until update check is finished
            try
            {
                isCheckInProgress.WaitOne(TimeSpan.FromSeconds(10));
            }
            finally
            {
                isCheckInProgress.ReleaseMutex();
            }


            installTargetVersion();
            
            }

        private void MainButtonAction(object sender, RoutedEventArgs e)
        {
            switch (currentMainAction)
            {
                case mainButtonAction.checking:
                case mainButtonAction.run:
                    startTheGame();
                    break;
                case mainButtonAction.install:
                    checkForUpdates();
                    updateTheGame();
                    break;
                case mainButtonAction.update:
                    updateTheGame();
                    break;
                case mainButtonAction.downloading:
                    break;
            }

        }

        private void PickGameFolder(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Select Muv Luv Girls Garden X game folder",

                Multiselect = false,

                InitialDirectory = Environment.CurrentDirectory
            };

            if (dialog.ShowDialog() == true)
            {
                gamePath = dialog.FolderName;
                Directory.CreateDirectory(gamePath);
                generateExpectedExecutableLocation();
                lastVersion = "unknown";
                if(System.IO.Path.Exists(expectedExecutableLocation))
                {
                    var res = MessageBox.Show("Found game files at specified location, do you want to download the newest version?", "Game Found", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (res == MessageBoxResult.Yes)
                    {
                        checkForUpdates();
                    }
                }
                else
                {
                    setMainAction(mainButtonAction.install);
                }


                saveCurrentConfigFile();
                gamePathTB.Text = gamePath;
            }
        }

        private void generateExpectedExecutableLocation()
        {
            try
            {
                expectedExecutableLocation = System.IO.Path.GetFullPath(System.IO.Path.Combine(gamePath, exec_name));
            }
            catch
            {
                Console.WriteLine($"Failed to resolve game executable path. path: {gamePath}\n name: {exec_name}");
            }

        }

        private bool checkIfGameIsRunningAndClose()
        {
            var processes = new List<Process>(Process.GetProcessesByName(exec_name));
            
            try
            {
                processes = processes.Where(p => p.MainModule?.FileName == expectedExecutableLocation).ToList();
            }
            catch (Exception ex)
            {
                showError(ex.Message);
                return false;
            }

            if (processes.Count == 0)
            {
                return true;
            }
            else
            {
                var result = MessageBox.Show("The game seems to be running, do you want to close it to continue?", "Game is running", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        foreach (var p in processes)
                        {
                            p.Kill();
                        }
                    }
                    catch (Exception ex)
                    {
                        //we can't continue if closing processes broke, game files might be in use
                        showError(ex.Message);
                        return false;
                    }
                    return true;

                }
                else
                {
                    return false;
                }
            }
        }

        private async void OpenReferal(object sender, RoutedEventArgs e)
        {
            
            string link = String.Empty;
            try
            {
                using var client = new HttpClient
                {
                    Timeout = TimeSpan.FromSeconds(5)
                };
                link = client.GetStringAsync("https://foxgirls.date/mlgg_referal").GetAwaiter().GetResult();
                if (new Uri(link).Scheme != Uri.UriSchemeHttps || new Uri(link).Scheme != Uri.UriSchemeHttp)
                {
                    //It doesn't appear to be a link, don't run it
                    link = "https://www.ero-labs.com/en/game/muv-luv-girls-garden-x";
                }

            }
            catch
            {
                //fallback to plain link if fetching referal fails
                link = "https://www.ero-labs.com/en/game/muv-luv-girls-garden-x";
            }
        
            Process.Start(new ProcessStartInfo
            {
                FileName = link,
                UseShellExecute = true
            });
        }

        private void ResetGamePath(object sender, RoutedEventArgs e)
        {
            gamePath = defaultPath;
            saveCurrentConfigFile();
            gamePathTB.Text = gamePath;
        }

        private void Redownload(object sender, RoutedEventArgs e)
        {
            checkForUpdates();
            updateTheGame();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            downloadCancelToken = true;
            if (fileDownloadStream != null)
            {
                fileDownloadStream.Close();
            }
        }

        private async void CopyReferal(object sender, RoutedEventArgs e)
        {
            string link = String.Empty;
            try
            {
                using var client = new HttpClient
                {
                    Timeout = TimeSpan.FromSeconds(5)
                };
                link = client.GetStringAsync("https://foxgirls.date/mlgg_referal").GetAwaiter().GetResult();
                if (new Uri(link).Scheme != Uri.UriSchemeHttps || new Uri(link).Scheme != Uri.UriSchemeHttp)
                {
                    //It doesn't appear to be a link, don't run it
                    link = "https://www.ero-labs.com/en/game/muv-luv-girls-garden-x";
                }

            }
            catch
            {
                //fallback to plain link if fetching referal fails
                link = "https://www.ero-labs.com/en/game/muv-luv-girls-garden-x";
            }

            Clipboard.SetText(link);
        }
    }


}