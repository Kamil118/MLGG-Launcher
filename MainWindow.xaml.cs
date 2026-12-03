<<<<<<< Updated upstream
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
using System.Runtime.CompilerServices;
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
        readonly string githubManifestUrl = "https://raw.githubusercontent.com/Kamil118/MLGG-Launcher/refs/heads/main/versionmanifest";
        readonly int manifestVersion = 1;

        Config config;

        FileStream? fileDownloadStream;

        static readonly Dictionary<mainButtonAction, string> mainButtonLabel = new()
        {
            [mainButtonAction.install] = "Install",

            [mainButtonAction.update] = "Update",
            [mainButtonAction.checking] = "Checking For Updates... (Click to play anyway)",
            [mainButtonAction.run] = "Launch",
            [mainButtonAction.downloading] = "Downloading..."

        };

        private volatile string downloadURL = string.Empty;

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
            config = new Config(this);
            gamePathTB.Text = config.gamePath;
            autoCheckbox.IsChecked = config.autoBoot;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            if (!config.isGameInstalled)
            {
                setMainAction(mainButtonAction.install);
            }

            
            
        }

        async void checkForLauncherUpdates()
        {
            try
            {

                var client = new HttpClient();
                if (int.Parse(await client.GetStringAsync(githubManifestUrl)) > manifestVersion)
                {
                    githubButton.Visibility = Visibility.Visible;
                }
            }
            catch
            {
                //if we can't confirm there is new version, don't bother user with any errors.
            }
        }


        public void showError(string message)
        {
            MessageBox.Show(message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        private void initConfig()
        {
            config = new Config(this);
        }

        async void performAutomaticUpdateAndStart()
        {
            await checkForUpdates();
            if (config.currentVersion != System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath))
            {
                await installTargetVersion();
            }
            startTheGame();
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

        private async Task checkForUpdates()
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
                    webView.Navigate(config.storeUrl);

                    bool success = await navTcs.Task;
                    if (!success)
                    {
                        showError("Couldn't load store page in the background. Restart the launcher to try again.");
                        setMainAction(mainButtonAction.run);

                        isCheckInProgress.ReleaseMutex();
                        return;
                    }

                    downloadURL = await WaitForElementTextAsync(webView, 10000);

                    if(System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath) != config.currentVersion)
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

        private async Task installTargetVersion()
        {
            checkIfGameIsRunningAndClose();
            setMainAction(mainButtonAction.downloading);
            Directory.CreateDirectory(config.gamePath);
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

            ZipFile.ExtractToDirectory(App.TMP_FILE_NAME, config.gamePath, overwriteFiles: true);
            File.Delete(App.TMP_FILE_NAME);
            config.currentVersion = System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath);
            setMainAction(mainButtonAction.run);
            isDownloadInProgress.ReleaseMutex();
        }

        void startTheGame()
        {
            if(File.Exists(config.expectedExecutableLocation))
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = config.expectedExecutableLocation,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(config.expectedExecutableLocation),
                    UseShellExecute = true
                };
                Process.Start(startInfo);
                Application.Current.Shutdown();
            }
        }

        async void updateTheGame()
            {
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

            if(downloadURL != String.Empty)
            {
                //let it run in the background
                //it will free the mutex once it's done
                installTargetVersion();
            }
            else
            {
                isDownloadInProgress.ReleaseMutex();
            }
            
         }

        private async void MainButtonAction(object sender, RoutedEventArgs e)
        {
            switch (currentMainAction)
            {
                case mainButtonAction.checking:
                case mainButtonAction.run:
                    startTheGame();
                    break;
                case mainButtonAction.install:
                    await checkForUpdates();
                    updateTheGame();
                    break;
                case mainButtonAction.update:
                    updateTheGame();
                    break;
                case mainButtonAction.downloading:
                    break;
            }

        }

        private async void PickGameFolder(object sender, RoutedEventArgs e)
        {

            string initDir = Environment.CurrentDirectory;

            if(Directory.Exists(Config.defaultGamePath))
            {
                initDir = System.IO.Path.GetFullPath(Config.defaultGamePath);
            }

            if (Directory.Exists(config.gamePath))
            {
                initDir = System.IO.Path.GetFullPath(config.gamePath);
            }

            var dialog = new OpenFolderDialog
            {
                Title = "Select Muv Luv Girls Garden X game folder",

                Multiselect = false,

                InitialDirectory = initDir
            };

            if (dialog.ShowDialog() == true)
            {
                config.gamePath = dialog.FolderName;
                Directory.CreateDirectory(config.gamePath);
                config.currentVersion = "unknown";
                if(System.IO.Path.Exists(config.expectedExecutableLocation))
                {
                    await checkForUpdates();

                    var res = MessageBox.Show("Found game files at specified location, do you want to download the newest version?", "Game Found", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (res == MessageBoxResult.No)
                    {
                        config.currentVersion = config.currentVersion = System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath);
                        setMainAction(mainButtonAction.run);
                    }
                    //check updates should have marked the game as to-update already.
                }
                else
                {
                    setMainAction(mainButtonAction.install);
                }

                gamePathTB.Text = config.gamePath;
            }
        }

        private bool checkIfGameIsRunningAndClose()
        {
            var processes = new List<Process>(Process.GetProcessesByName(config.execName));
            
            try
            {
                processes = processes.Where(p => p.MainModule?.FileName == config.expectedExecutableLocation).ToList();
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
            config.gamePath = Config.defaultGamePath;
            gamePathTB.Text = config.gamePath;
        }

        private async void Redownload(object sender, RoutedEventArgs e)
        {
            await checkForUpdates();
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

        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
            config.autoBoot = true;
        }

        private void CheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            config.autoBoot = false;
        }

        private async void Window_ContentRendered(object sender, EventArgs e)
        {
            if (config.isGameInstalled)
                if (config.autoBoot)
                {
                    performAutomaticUpdateAndStart();
                }
                else
                {
                    checkForUpdates();
                }

        }
    }


=======
﻿using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.DirectoryServices.ActiveDirectory;
using System.IO;
using System.IO.Compression;
using System.Linq.Expressions;
using System.Net.Http;
using System.Runtime.CompilerServices;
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
        readonly string githubManifestUrl = "https://raw.githubusercontent.com/Kamil118/MLGG-Launcher/refs/heads/main/versionmanifest";
        readonly int manifestVersion = 1;

        Config config;

        FileStream? fileDownloadStream;

        static readonly Dictionary<mainButtonAction, string> mainButtonLabel = new()
        {
            [mainButtonAction.install] = "Install",
            [mainButtonAction.update] = "Update",
            [mainButtonAction.checking] = "Checking For Updates... (Click to play anyway)",
            [mainButtonAction.run] = "Launch",
            [mainButtonAction.downloading] = "Downloading..."

        };

        private volatile string downloadURL = string.Empty;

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
            config = new Config(this);
            gamePathTB.Text = config.gamePath;
            autoCheckbox.IsChecked = config.autoBoot;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            if (!config.isGameInstalled)
            {
                setMainAction(mainButtonAction.install);
            }

            
            
        }

        async void checkForLauncherUpdates()
        {
            try
            {

                var client = new HttpClient();
                if (int.Parse(await client.GetStringAsync(githubManifestUrl)) > manifestVersion)
                {
                    githubButton.Visibility = Visibility.Visible;
                }
            }
            catch
            {
                //if we can't confirm there is new version, don't bother user with any errors.
            }
        }


        public void showError(string message)
        {
            MessageBox.Show(message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        private void initConfig()
        {
            config = new Config(this);
        }

        async void performAutomaticUpdateAndStart()
        {
            await checkForUpdates();
            if (config.currentVersion != System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath))
            {
                await installTargetVersion();
            }
            startTheGame();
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

        private async Task checkForUpdates()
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
                    webView.Navigate(config.storeUrl);

                    bool success = await navTcs.Task;
                    if (!success)
                    {
                        showError("Couldn't load store page in the background. Restart the launcher to try again.");
                        setMainAction(mainButtonAction.run);

                        isCheckInProgress.ReleaseMutex();
                        return;
                    }

                    downloadURL = await WaitForElementTextAsync(webView, 10000);

                    if(System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath) != config.currentVersion)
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

        private async Task installTargetVersion()
        {
            checkIfGameIsRunningAndClose();
            setMainAction(mainButtonAction.downloading);
            Directory.CreateDirectory(config.gamePath);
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

            ZipFile.ExtractToDirectory(App.TMP_FILE_NAME, config.gamePath, overwriteFiles: true);
            File.Delete(App.TMP_FILE_NAME);
            config.currentVersion = System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath);
            setMainAction(mainButtonAction.run);
            isDownloadInProgress.ReleaseMutex();
        }

        void startTheGame()
        {
            if(File.Exists(config.expectedExecutableLocation))
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = config.expectedExecutableLocation,
                    WorkingDirectory = System.IO.Path.GetDirectoryName(config.expectedExecutableLocation),
                    UseShellExecute = true
                };
                Process.Start(startInfo);
                Application.Current.Shutdown();
            }
        }

        async void updateTheGame()
            {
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

            if(downloadURL != String.Empty)
            {
                //let it run in the background
                //it will free the mutex once it's done
                installTargetVersion();
            }
            else
            {
                isDownloadInProgress.ReleaseMutex();
            }
            
         }

        private async void MainButtonAction(object sender, RoutedEventArgs e)
        {
            switch (currentMainAction)
            {
                case mainButtonAction.checking:
                case mainButtonAction.run:
                    startTheGame();
                    break;
                case mainButtonAction.install:
                    await checkForUpdates();
                    updateTheGame();
                    break;
                case mainButtonAction.update:
                    updateTheGame();
                    break;
                case mainButtonAction.downloading:
                    break;
            }

        }

        private async void PickGameFolder(object sender, RoutedEventArgs e)
        {

            string initDir = Environment.CurrentDirectory;

            if(Directory.Exists(Config.defaultGamePath))
            {
                initDir = System.IO.Path.GetFullPath(Config.defaultGamePath);
            }

            if (Directory.Exists(config.gamePath))
            {
                initDir = System.IO.Path.GetFullPath(config.gamePath);
            }

            var dialog = new OpenFolderDialog
            {
                Title = "Select Muv Luv Girls Garden X game folder",

                Multiselect = false,

                InitialDirectory = initDir
            };

            if (dialog.ShowDialog() == true)
            {
                config.gamePath = dialog.FolderName;
                Directory.CreateDirectory(config.gamePath);
                config.currentVersion = "unknown";
                if(System.IO.Path.Exists(config.expectedExecutableLocation))
                {
                    await checkForUpdates();

                    var res = MessageBox.Show("Found game files at specified location, do you want to download the newest version?", "Game Found", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (res == MessageBoxResult.No)
                    {
                        config.currentVersion = config.currentVersion = System.IO.Path.GetFileName(new Uri(downloadURL).AbsolutePath);
                        setMainAction(mainButtonAction.run);
                    }
                    //check updates should have marked the game as to-update already.
                }
                else
                {
                    setMainAction(mainButtonAction.install);
                }

                gamePathTB.Text = config.gamePath;
            }
        }

        private bool checkIfGameIsRunningAndClose()
        {
            var processes = new List<Process>(Process.GetProcessesByName(config.execName));
            
            try
            {
                processes = processes.Where(p => p.MainModule?.FileName == config.expectedExecutableLocation).ToList();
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
            config.gamePath = Config.defaultGamePath;
            gamePathTB.Text = config.gamePath;
        }

        private async void Redownload(object sender, RoutedEventArgs e)
        {
            await checkForUpdates();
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

        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
            config.autoBoot = true;
        }

        private void CheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            config.autoBoot = false;
        }

        private async void Window_ContentRendered(object sender, EventArgs e)
        {
            checkForLauncherUpdates();
            if (config.isGameInstalled)
                if (config.autoBoot)
                {
                    performAutomaticUpdateAndStart();
                }
                else
                {
                    checkForUpdates();
                }

        }

        private void githubButton_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/Kamil118/MLGG-Launcher/releases/latest",
                UseShellExecute = true
            });
        }
    }


>>>>>>> Stashed changes
}