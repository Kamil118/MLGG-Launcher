using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MLGG_Launcher
{
    internal class Config
    {

        private bool _initialized = false;

        public static readonly string defaultGamePath = "./game";
        
        public static readonly string configFile = "./mlggconfig.conf";

        public static readonly string defaultVersionName = "Unknown";

        public static readonly string defaultStoreURL = "https://www.ero-labs.com/en/game/muv-luv-girls-garden-x";

        public static readonly string defaultStoreApiEndpoint = "https://www.ero-labs.com/api/getSingleHGame?id=283";

        public static readonly string defaultExecutableName = "muv_luv_girlsgardenx_cl.exe";

        public static readonly int defaultAutoWaittime = 5000;

        MainWindow parent;
        public string gamePath
        {
            get;
            set
            {
                field = value;
                expectedExecutableLocation = Path.Combine(gamePath, execName);
                saveCurrentConfig();
            }
        } = defaultGamePath;


        public string currentVersion
        {
            get;
            set
            {
                field = value;
                saveCurrentConfig();
            }
        } = defaultVersionName;

        public bool autoBoot
        {
            get;
            set
            {
                field = value;
                saveCurrentConfig();
            }
        } = false;

        public string storeUrl
        {
            get;
            set
            {
                field = value;
                saveCurrentConfig();
            }
        } = defaultStoreURL;

        public string execName
        {
            get;
            set
            {
                field = value;
                expectedExecutableLocation = Path.Combine(gamePath, execName);
                saveCurrentConfig();
            }
        } = defaultExecutableName;

        public string storeApiEndpoint
        {
            get;
            set
            {
                field = value;
                saveCurrentConfig();
            }
        } = defaultStoreApiEndpoint;

        public int autoBootWaitTime
        {
            get;
            set
            {
                field = value;
                saveCurrentConfig();
            }
        } = defaultAutoWaittime;

        public void saveCurrentConfig()
        {
            //reject updates on initial read
            if(!_initialized)
            {
                return;
            }

            try
            {
                using TextWriter w = new StreamWriter(configFile);
                w.Write($"gamePath={gamePath}\n");
                w.Write($"lastVersion={currentVersion}\n"); //yeahh, I know. let's not break old config names
                w.Write($"autoBootWaitTime={autoBootWaitTime}\n");
                if(autoBoot == true)
                {
                    w.Write($"auto=true\n");
                }
                if(storeUrl != defaultStoreURL)
                {
                    w.Write($"storeURL={storeUrl}\n");
                }
                if(execName != defaultExecutableName)
                {
                    w.Write($"execName={execName}\n");
                }
                if (storeApiEndpoint != defaultStoreApiEndpoint)
                {
                    w.Write($"storeApiEndpoint={storeApiEndpoint}\n");
                }

            }
            catch (Exception ex)
            {
                parent.showError(ex.Message);
            }

        }

        // non-persistent:

        public string expectedExecutableLocation = Path.Combine(defaultGamePath,defaultExecutableName);

        public bool isGameInstalled = false;


        private void loadConfig()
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

                    match = Regex.Match(config, "^lastVersion=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        currentVersion = match.Groups[1].Value.Trim();
                    }

                    match = Regex.Match(config, "^autoBootWaitTime=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        int result;
                        if(int.TryParse(match.Groups[1].Value.Trim(), out result))
                        {
                            autoBootWaitTime = result;
                        }
                    }

                    match = Regex.Match(config, "^storeURL=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        storeUrl = match.Groups[1].Value.Trim();
                    }

                    match = Regex.Match(config, "^execName=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        execName = match.Groups[1].Value.Trim();
                    }

                    match = Regex.Match(config, "^auto=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        if(match.Groups[1].Value.Trim() == "true")
                        {
                            autoBoot = true;
                        }
                    }

                    match = Regex.Match(config, "^storeApiEndpoint=(.+)", RegexOptions.Multiline);
                    if (match.Success)
                    {
                        storeApiEndpoint = match.Groups[1].Value.Trim();
                    }


                    checkIfGameInExpectedLocation();

                    //file read properly, don't no need to rewrite it
                    _initialized = true;
                    return;
                }
                catch (Exception ex)
                {
                    parent.showError(ex.Message);
                    checkIfGameInExpectedLocation();
                    _initialized = true;
                    return; //don't try overwriting config if it fails to parse
                }
            }
            checkIfGameInExpectedLocation();
            _initialized = true;
            saveCurrentConfig();
        }

        private void checkIfGameInExpectedLocation()
        {
            if (expectedExecutableLocation != string.Empty && File.Exists(expectedExecutableLocation))
            {
                isGameInstalled = true;
            }
        }

        public Config(MainWindow p) {
            parent = p;
            loadConfig();
        }
    }
}
