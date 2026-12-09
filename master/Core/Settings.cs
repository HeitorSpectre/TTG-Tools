using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace TTG_Tools
{
    [Serializable()]
    public class Settings
    {
        private static readonly object SaveLock = new object();

        public static string ConfigDirectory
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (String.IsNullOrEmpty(appData))
                {
                    return AppDomain.CurrentDomain.BaseDirectory;
                }

                return Path.Combine(appData, "TTG Tools");
            }
        }

        public static string ConfigPath
        {
            get
            {
                return Path.Combine(ConfigDirectory, "config.xml");
            }
        }

        public static string LegacyConfigPath
        {
            get
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.xml");
            }
        }

        public static string EnsureConfigAvailable()
        {
            string xmlPath = ConfigPath;
            if (File.Exists(xmlPath))
            {
                return xmlPath;
            }

            string legacyPath = LegacyConfigPath;
            if (!File.Exists(legacyPath))
            {
                return xmlPath;
            }

            if (String.Equals(Path.GetFullPath(legacyPath), Path.GetFullPath(xmlPath), StringComparison.OrdinalIgnoreCase))
            {
                return xmlPath;
            }

            Directory.CreateDirectory(ConfigDirectory);
            File.Copy(legacyPath, xmlPath, false);
            return xmlPath;
        }

        /// <summary>
        /// Deserializes the active config.xml into a <see cref="Settings"/>, or returns null when
        /// there is no config yet or it can't be read. Used at startup (Program.Main) to read the
        /// interface language before any form is built. Never throws.
        /// </summary>
        public static Settings LoadConfigOrNull()
        {
            Settings loaded;
            if (TryDeserialize(ConfigPath, out loaded))
                return loaded;

            //An interrupted write or forced shutdown must not silently reset every option.
            //Use the last atomic backup, then the legacy config, then the most recently saved
            //profile (SaveConfig mirrors the active settings there after every successful save).
            if (TryDeserialize(ConfigPath + ".bak", out loaded))
                return loaded;

            if (!String.Equals(Path.GetFullPath(LegacyConfigPath), Path.GetFullPath(ConfigPath),
                    StringComparison.OrdinalIgnoreCase)
                && TryDeserialize(LegacyConfigPath, out loaded))
                return loaded;

            try
            {
                if (Directory.Exists(ProfilesDirectory))
                {
                    string[] profiles = Directory.GetFiles(ProfilesDirectory, "*.xml");
                    Array.Sort(profiles, delegate (string left, string right)
                    {
                        return File.GetLastWriteTimeUtc(right).CompareTo(File.GetLastWriteTimeUtc(left));
                    });

                    foreach (string profile in profiles)
                    {
                        if (!TryDeserialize(profile, out loaded))
                            continue;

                        loaded.activeProfile = SanitizeProfileName(Path.GetFileNameWithoutExtension(profile));
                        return loaded;
                    }
                }
            }
            catch
            {
                //Loading settings is best-effort; callers retain their existing defaults.
            }

            return null;
        }

        public static void SaveConfig(Settings settings)
        {
            string xmlPath = ConfigPath;
            Directory.CreateDirectory(ConfigDirectory);

            SerializeTo(settings, xmlPath);

            //Keep the active profile file in sync with the live settings, so switching
            //away and back never loses changes made to the current profile.
            if (settings != null && !String.IsNullOrWhiteSpace(settings.activeProfile))
            {
                try { SaveProfile(settings.activeProfile, settings); }
                catch { /* profile mirror is best-effort; config.xml is the source of truth */ }
            }
        }

        //Games added after v.1.16.3 at the end of the list, before the list was put back in release order.
        //Configs saved before encKeyGame existed store a position in that old list (1.16.3 / 1.16.4).
        private static readonly string[] LegacyTailGames =
        {
            "Sam & Max 102: Situation Comedy (Demo 2007)",
            "Sam & Max 103: The Mole, The Mob, and the Meatball (Demo 2007)",
            "Sam & Max 104: Abe Lincoln Must Die! (Demo 2007)",
            "Sam & Max 105: Reality 2.0 (Demo 2007)",
            "Sam & Max 106: Bright Side of the Moon (Demo 2007)",
            "Bone: The Great Cow Race (German 2007)"
        };

        /// <summary>
        /// Points encKeyIndex at the saved game in the current list: by name (encKeyGame) when the config has
        /// one, otherwise by translating the position of the old list. Does nothing before the list is built.
        /// </summary>
        public static void ResolveGameKey(Settings settings)
        {
            var list = MainMenu.gamelist;
            if (settings == null || list == null || list.Count == 0) return;

            if (!String.IsNullOrEmpty(settings.encKeyGame))
            {
                int byName = list.FindIndex(g => g.gamename == settings.encKeyGame);
                if (byName >= 0) settings.encKeyIndex = byName;
                return;
            }

            if (settings.encKeyIndex < 0) return;

            var legacy = new List<string>();
            foreach (var g in list)
                if (Array.IndexOf(LegacyTailGames, g.gamename) < 0) legacy.Add(g.gamename);
            legacy.AddRange(LegacyTailGames);

            if (settings.encKeyIndex >= legacy.Count) return;
            int moved = list.FindIndex(g => g.gamename == legacy[settings.encKeyIndex]);
            if (moved >= 0)
            {
                settings.encKeyIndex = moved;
                settings.encKeyGame = list[moved].gamename;
            }
        }

        private static void SerializeTo(Settings settings, string path)
        {
            if (settings == null)
                throw new ArgumentNullException("settings");

            if (settings.encKeyIndex >= 0 && settings.encKeyIndex < MainMenu.gamelist.Count)
                settings.encKeyGame = MainMenu.gamelist[settings.encKeyIndex].gamename;

            lock (SaveLock)
            {
                string directory = Path.GetDirectoryName(path);
                if (!String.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                string temporaryPath = path + ".tmp";
                string backupPath = path + ".bak";

                try
                {
                    XmlSerializer xmlS = new XmlSerializer(typeof(Settings));
                    using (TextWriter xmlW = new StreamWriter(temporaryPath, false))
                    {
                        xmlS.Serialize(xmlW, settings);
                    }

                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Replace(temporaryPath, path, backupPath, true);
                        }
                        catch
                        {
                            //File.Replace may be unavailable on unusual file systems. Preserve a
                            //known-good copy before using the compatible fallback.
                            File.Copy(path, backupPath, true);
                            File.Copy(temporaryPath, path, true);
                            File.Delete(temporaryPath);
                        }
                    }
                    else
                    {
                        File.Move(temporaryPath, path);
                    }
                }
                finally
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
            }
        }

        private static bool TryDeserialize(string path, out Settings settings)
        {
            settings = null;
            if (String.IsNullOrEmpty(path) || !File.Exists(path))
                return false;

            try
            {
                XmlSerializer xmlS = new XmlSerializer(typeof(Settings));
                using (XmlReader reader = new XmlTextReader(path))
                {
                    settings = (Settings)xmlS.Deserialize(reader);
                    ResolveGameKey(settings);
                    return settings != null;
                }
            }
            catch
            {
                settings = null;
                return false;
            }
        }

        #region Profiles (Issue #84)
        //Profiles are named snapshots of the whole settings, stored one XML file each.
        //config.xml stays the active/live settings file (fully backward compatible); the
        //active profile file simply mirrors it so users can switch configs per game.
        public static string ProfilesDirectory
        {
            get { return Path.Combine(ConfigDirectory, "Profiles"); }
        }

        public static string GetProfilePath(string name)
        {
            return Path.Combine(ProfilesDirectory, SanitizeProfileName(name) + ".xml");
        }

        //Strips characters that aren't valid in a file name so a profile name is safe on disk.
        public static string SanitizeProfileName(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) return "Default";

            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c.ToString(), "");
            }

            name = name.Trim();
            return String.IsNullOrEmpty(name) ? "Default" : name;
        }

        public static string[] ListProfiles()
        {
            try
            {
                if (!Directory.Exists(ProfilesDirectory)) return new string[0];

                string[] files = Directory.GetFiles(ProfilesDirectory, "*.xml");
                var names = new System.Collections.Generic.List<string>(files.Length);
                foreach (string f in files) names.Add(Path.GetFileNameWithoutExtension(f));
                names.Sort(StringComparer.OrdinalIgnoreCase);
                return names.ToArray();
            }
            catch
            {
                return new string[0];
            }
        }

        public static bool ProfileExists(string name)
        {
            return File.Exists(GetProfilePath(name));
        }

        public static void SaveProfile(string name, Settings settings)
        {
            Directory.CreateDirectory(ProfilesDirectory);
            SerializeTo(settings, GetProfilePath(name));
        }

        public static Settings LoadProfile(string name)
        {
            string path = GetProfilePath(name);
            Settings loaded;
            if (!TryDeserialize(path, out loaded) && !TryDeserialize(path + ".bak", out loaded))
                return null;

            //Make sure the loaded settings know which profile they belong to.
            loaded.activeProfile = SanitizeProfileName(name);
            return loaded;
        }

        public static void DeleteProfile(string name)
        {
            string path = GetProfilePath(name);
            if (File.Exists(path)) File.Delete(path);
        }

        //Ensures at least one profile exists. On first run after this feature ships, the
        //user's existing config becomes the "Default" profile with no data loss.
        public static void EnsureDefaultProfile(Settings settings)
        {
            if (settings == null) return;

            try
            {
                if (String.IsNullOrWhiteSpace(settings.activeProfile))
                    settings.activeProfile = "Default";

                if (ListProfiles().Length == 0)
                {
                    SaveProfile(settings.activeProfile, settings);
                }
            }
            catch { /* profiles are optional; never block startup on them */ }
        }
        #endregion

        /// <summary>
        /// When the user hasn't configured Input/Output folders yet, create default
        /// "Input" and "Output" folders next to the executable and point the settings
        /// at them. Only fills in paths that are empty, so users who already configured
        /// their own folders are never overridden.
        /// </summary>
        public static void EnsureDefaultFolders(Settings settings)
        {
            if (settings == null) return;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;

            if (String.IsNullOrWhiteSpace(settings.pathForInputFolder))
            {
                try
                {
                    string input = Path.Combine(baseDir, "Input");
                    Directory.CreateDirectory(input);
                    settings.pathForInputFolder = input;
                }
                catch { /* keep the path empty if the folder can't be created */ }
            }

            if (String.IsNullOrWhiteSpace(settings.pathForOutputFolder))
            {
                try
                {
                    string output = Path.Combine(baseDir, "Output");
                    Directory.CreateDirectory(output);
                    settings.pathForOutputFolder = output;
                }
                catch { /* keep the path empty if the folder can't be created */ }
            }
        }

        private string _pathForInputFolder;
        private string _pathForOutputFolder;
        private int _ASCII_N;
        private bool _deleteD3DTXafterImport;
        private bool _deleteDDSafterImport;
        //Extract textures as PNG (and convert back on import) instead of DDS, for beginner-friendly editing.
        private bool _extractTexturesAsPng;
        private bool _importingOfName;
        private bool _sortSameString;
        private bool _exportRealID;
        private int _unicodeSettings;
        private bool _clearMessages; //For Auto (De)Packer
        private bool _ignoreEmptyStrings;

        private bool _encLangdb;
        private bool _encDDSonly;
        private bool _encNewLua;
        private bool _iOSsupport; //for PVR textures
        private bool _customKey;
        private bool _tsvFormat;
        private int _encKeyIndex;
        private int _versionEnc;
        private int _modCreatorGameIndex;
        private string _modCreatorGame = ""; //Saved by name: the game list grows and is kept in release order
        private string _modCreatorPlatform = "";
        private string _encCustomKey;

        private string _inputDirPath; //For Archive Packer
        private string _archivePath;
        private bool _encryptLuaInArchive;
        private bool _compressArchive;
        private bool _oldXmode;
        private bool _encArchive;
        private int _archiveFormat;
        private int _versionArchiveIndex;
        private int _archiveVersionNumber = -1; //-1 = not saved yet, derive it from versionArchiveIndex
        private int _archivePlatform = 2; //Platform id written in old .ttarch headers (2 = PC)
        private bool _swizzleNintendoSwitch;
        private bool _newTxtFormat;
        private bool _changeLangFlags;
        private bool _swizzlePS4;
        private bool _swizzleXbox360;
        private bool _swizzlePSVita;
        private bool _swizzleNintendoWii;
        private bool _swizzleNintendoWiiU;
        private bool _swizzlePS3;
        private bool _swizzlePS2;
        private bool _supportTwdNintendoSwitch;

        //Telltale Explorer Style text format ([id] / Category= / Speech=) for export and import.
        private bool _telltaleExplorerFormat;

        //Name of the currently active settings profile (Issue #84: lets users keep one
        //named configuration per game instead of reconfiguring the single global config).
        private string _activeProfile = "Default";

        //Text normalization options applied to translated strings during import (mainly useful for CJK localizations).
        private bool _removeBlanksBetweenCjkCharsInImport;
        private bool _replaceDotToChinesePeriodInImport;
        private bool _normalizePunctuationBeforeNewlineInImport = true;

        private int _languageIndex;

        //UI language of the tool itself (the LanguageCode of a Languages/*.lang file, e.g. "pt-BR").
        //Empty means English (the in-source baseline). Separate from languageIndex, which is the
        //ASCII/codepage of the game text being translated.
        private string _interfaceLanguage = "";

        private int _luaVersionIndex = 1;
        private int _workflowMode = 0;

        [XmlAttribute("pathForInputFolder")]
        public string pathForInputFolder
        {
            get
            {
                return _pathForInputFolder;
            }
            set
            {
                _pathForInputFolder = value;
            }
        }

        [XmlAttribute("pathForOutputFolder")]
        public string pathForOutputFolder
        {
            get
            {
                return _pathForOutputFolder;
            }
            set
            {
                _pathForOutputFolder = value;
            }
        }

        [XmlAttribute("clearMessages")]
        public bool clearMessages
        {
            get
            {
                return _clearMessages;
            }
            set
            {
                _clearMessages = value;
            }
        }
        
        [XmlAttribute("ASCII_N")]
        public int ASCII_N
        {
            get
            {
                return _ASCII_N;
            }
            set
            {
                _ASCII_N = value;
            }
        }
        
        [XmlAttribute("deleteD3DTXafterImport")]
        public bool deleteD3DTXafterImport
        {
            get
            {
                return _deleteD3DTXafterImport;
            }
            set
            {
                _deleteD3DTXafterImport = value;
            }
        }

        [XmlAttribute("deleteDDSafterImport")]
        public bool deleteDDSafterImport
        {
            get
            {
                return _deleteDDSafterImport;
            }
            set
            {
                _deleteDDSafterImport = value;
            }
        }

        [XmlAttribute("extractTexturesAsPng")]
        public bool extractTexturesAsPng
        {
            get
            {
                return _extractTexturesAsPng;
            }
            set
            {
                _extractTexturesAsPng = value;
            }
        }

        [XmlAttribute("importingOfName")]
        public bool importingOfName
        {
            get
            {
                return _importingOfName;
            }
            set
            {
                _importingOfName = value;
            }
        }

        [XmlAttribute("sortSameString")]
        public bool sortSameString
        {
            get
            {
                return _sortSameString;
            }
            set
            {
                _sortSameString = value;
            }
        }

        [XmlAttribute("exportRealID")]
        public bool exportRealID
        {
            get
            {
                return _exportRealID;
            }
            set
            {
                _exportRealID = value;
            }
        }

        [XmlAttribute("unicodeMode")]
        public int unicodeSettings
        {
            get
            {
                return _unicodeSettings;
            }
            set
            {
                _unicodeSettings = value;
            }
        }

        [XmlAttribute("encLangdb")]
        public bool encLangdb
        {
            get
            {
                return _encLangdb;
            }
            set
            {
                _encLangdb = value;
            }
        }

        [XmlAttribute("encDDSonly")]
        public bool encDDSonly
        {
            get
            {
                return _encDDSonly;
            }
            set
            {
                _encDDSonly = value;
            }
        }

        [XmlAttribute("encNewLua")]
        public bool encNewLua
        {
            get
            {
                return _encNewLua;
            }
            set
            {
                _encNewLua = value;
            }
        }

        [XmlAttribute("luaVersionIndex")]
        public int luaVersionIndex
        {
            get { return _luaVersionIndex; }
            set { _luaVersionIndex = value; }
        }

        [XmlAttribute("workflowMode")]
        public int workflowMode
        {
            get { return _workflowMode; }
            set { _workflowMode = value; }
        }

        [XmlAttribute("iOSsupport")]
        public bool iOSsupport
        {
            get
            {
                return _iOSsupport;
            }
            set
            {
                _iOSsupport = value;
            }
        }

        [XmlAttribute("customKey")]
        public bool customKey
        {
            get
            {
                return _customKey;
            }
            set
            {
                _customKey = value;
            }
        }
        
        [XmlAttribute("tsvFormat")]
        public bool tsvFormat
        {
            get
            {
                return _tsvFormat;
            }
            set
            {
                _tsvFormat = value;
            }
        }

        [XmlAttribute("telltaleExplorerFormat")]
        public bool telltaleExplorerFormat
        {
            get
            {
                return _telltaleExplorerFormat;
            }
            set
            {
                _telltaleExplorerFormat = value;
            }
        }

        [XmlAttribute("encKeyIndex")]
        public int encKeyIndex
        {
            get
            {
                return _encKeyIndex;
            }
            set
            {
                _encKeyIndex = value;
            }
        }

        //Name of the selected game (MainMenu.gamelist[encKeyIndex].gamename). Written on every save so the
        //selection survives changes in the order of the game list; see ResolveGameKey.
        [XmlAttribute("encKeyGame")]
        public string encKeyGame { get; set; }

        [XmlAttribute("versionEnc")]
        public int versionEnc
        {
            get
            {
                return _versionEnc;
            }
            set
            {
                _versionEnc = value;
            }
        }

        [XmlAttribute("modCreatorGame")]
        public string modCreatorGame
        {
            get
            {
                return _modCreatorGame;
            }
            set
            {
                _modCreatorGame = value;
            }
        }

        [XmlAttribute("modCreatorPlatform")]
        public string modCreatorPlatform
        {
            get
            {
                return _modCreatorPlatform;
            }
            set
            {
                _modCreatorPlatform = value;
            }
        }

        [XmlAttribute("modCreatorGameIndex")]
        public int modCreatorGameIndex
        {
            get
            {
                return _modCreatorGameIndex;
            }
            set
            {
                _modCreatorGameIndex = value;
            }
        }

        [XmlAttribute("encCustomKey")]
        public string encCustomKey
        {
            get
            {
                return _encCustomKey;
            }
            set
            {
                _encCustomKey = value;
            }
        }

        [XmlAttribute("inputDirPath")] //For Archive Packer
        public string inputDirPath
        {
            get
            {
                return _inputDirPath;
            }
            set
            {
                _inputDirPath = value;
            }
        }

        [XmlAttribute("archivePath")]
        public string archivePath
        {
            get
            {
                return _archivePath;
            }
            set
            {
                _archivePath = value;
            }
        }

        [XmlAttribute("encArchive")]
        public bool encArchive
        {
            get
            {
                return _encArchive;
            }
            set
            {
                _encArchive = value;
            }
        }

        [XmlAttribute("encryptLuaInArchive")] //Need for mobile versions
        public bool encryptLuaInArchive
        {
            get
            {
                return _encryptLuaInArchive;
            }
            set
            {
                _encryptLuaInArchive = value;
            }
        }

        [XmlAttribute("compressArchive")]
        public bool compressArchive
        {
            get
            {
                return _compressArchive;
            }
            set
            {
                _compressArchive = value;
            }
        }

        [XmlAttribute("oldXmode")] //For very old Telltale games
        public bool oldXmode
        {
            get
            {
                return _oldXmode;
            }
            set
            {
                _oldXmode = value;
            }
        }

        [XmlAttribute("archiveFormat")] //TTARCH (0) or TTARCH2 (1)
        public int archiveFormat
        {
            get
            {
                return _archiveFormat;
            }
            set
            {
                _archiveFormat = value;
            }
        }

        [XmlAttribute("versionArchiveIndex")]
        public int versionArchiveIndex
        {
            get
            {
                return _versionArchiveIndex;
            }
            set
            {
                _versionArchiveIndex = value;
            }
        }

        [XmlAttribute("archiveVersionNumber")]
        public int archiveVersionNumber
        {
            get
            {
                return _archiveVersionNumber;
            }
            set
            {
                _archiveVersionNumber = value;
            }
        }

        [XmlAttribute("archivePlatform")]
        public int archivePlatform
        {
            get
            {
                return _archivePlatform;
            }
            set
            {
                _archivePlatform = value;
            }
        }

        [XmlAttribute("swizzleNintendoSwitch")]

        public bool swizzleNintendoSwitch
        {
            get
            {
                return _swizzleNintendoSwitch;
            }
            set
            {
                _swizzleNintendoSwitch = value;
            }
        }

        [XmlAttribute("newTxtFormat")]
        public bool newTxtFormat
        {
            get
            {
                return _newTxtFormat;
            }
            set
            {
                _newTxtFormat = value;
            }
        }

        [XmlAttribute("changeLangFlags")]
        public bool changeLangFlags
        {
            get 
            {
                return _changeLangFlags;
            }
            set 
            {
                _changeLangFlags = value;
            }
        }

        [XmlAttribute("ignoreEmptyStrings")]
        public bool ignoreEmptyStrings
        {
            get
            {
                return _ignoreEmptyStrings;
            }
            set
            {
                _ignoreEmptyStrings = value;
            }
        }

        [XmlAttribute("activeProfile")]
        public string activeProfile
        {
            get
            {
                return _activeProfile;
            }
            set
            {
                _activeProfile = value;
            }
        }

        [XmlAttribute("removeBlanksBetweenCjkCharsInImport")]
        public bool removeBlanksBetweenCjkCharsInImport
        {
            get
            {
                return _removeBlanksBetweenCjkCharsInImport;
            }
            set
            {
                _removeBlanksBetweenCjkCharsInImport = value;
            }
        }

        [XmlAttribute("replaceDotToChinesePeriodInImport")]
        public bool replaceDotToChinesePeriodInImport
        {
            get
            {
                return _replaceDotToChinesePeriodInImport;
            }
            set
            {
                _replaceDotToChinesePeriodInImport = value;
            }
        }

        [XmlAttribute("normalizePunctuationBeforeNewlineInImport")]
        public bool normalizePunctuationBeforeNewlineInImport
        {
            get
            {
                return _normalizePunctuationBeforeNewlineInImport;
            }
            set
            {
                _normalizePunctuationBeforeNewlineInImport = value;
            }
        }

        [XmlAttribute("swizzlePS4")]
        public bool swizzlePS4
        {
            get
            {
                return _swizzlePS4;
            }
            set
            {
                _swizzlePS4 = value;
            }
        }

        [XmlAttribute("swizzleXbox360")]
        public bool swizzleXbox360
        {
            get
            {
                return _swizzleXbox360;
            }
            set
            {
                _swizzleXbox360 = value;
            }
        }

        [XmlAttribute("swizzlePSVita")]
        public bool swizzlePSVita
        {
            get
            {
                return _swizzlePSVita;
            }
            set
            {
                _swizzlePSVita = value;
            }
        }

        [XmlAttribute("swizzleNintendoWii")]
        public bool swizzleNintendoWii
        {
            get
            {
                return _swizzleNintendoWii;
            }
            set
            {
                _swizzleNintendoWii = value;
            }
        }

        [XmlAttribute("swizzleNintendoWiiU")]
        public bool swizzleNintendoWiiU
        {
            get
            {
                return _swizzleNintendoWiiU;
            }
            set
            {
                _swizzleNintendoWiiU = value;
            }
        }

        [XmlAttribute("swizzlePS3")]
        public bool swizzlePS3
        {
            get
            {
                return _swizzlePS3;
            }
            set
            {
                _swizzlePS3 = value;
            }
        }

        [XmlAttribute("swizzlePS2")]
        public bool swizzlePS2
        {
            get
            {
                return _swizzlePS2;
            }
            set
            {
                _swizzlePS2 = value;
            }
        }

        [XmlAttribute("ASCIILanguageIndex")]
        public int languageIndex
        {
            get
            {
                return _languageIndex;
            }
            set
            {
                _languageIndex = value;
            }
        }

        [XmlAttribute("supportTwdNintendoSwitch")]
        public bool supportTwdNintendoSwitch
        {
            get
            {
                return _supportTwdNintendoSwitch;
            }
            set
            {
                _supportTwdNintendoSwitch = value;
            }
        }

        [XmlAttribute("interfaceLanguage")]
        public string interfaceLanguage
        {
            get
            {
                return _interfaceLanguage;
            }
            set
            {
                _interfaceLanguage = value;
            }
        }

        public Settings(
            string _pathForInputFolder,
            string _pathForOutputFolder,
            int _ASCII_N,
            bool _deleteD3DTXafterImport,
            bool _deleteDDSafterImport,
            bool _importingOfName,
            bool _sortSameString,
            bool _exportRealID,
            int _unicodeSettings,
            bool _encLangdb,
            bool _encDDSonly,
            bool _encNewLua,
            bool _iOSsupport,
            bool _customKey,
            bool _tsvFormat,
            int _encKeyIndex,
            int _versionEnc,
            string _encCustomKey,
            string _inputDirPath,
            string _archivePath,
            bool _encArchive,
            bool _encryptLuaInArchive,
            bool _compressArchive,
            bool _oldXmode,
            int _archiveFormat,
            int _versionArchiveIndex,
            bool _swizzleNintendoSwitch,
            bool _clearMessages,
            bool _newTxtFormat, 
            bool _changeLangFlags,
            bool _ignoreEmptyStrings,
            bool _swizzlePS4,
            bool _swizzleXbox360,
            bool _swizzlePSVita,
            bool _swizzleNintendoWii,
            bool _swizzlePS2,
            int _languageIndex,
            bool _supportTwdNintendoSwitch)
        {
            this.ASCII_N = _ASCII_N;
            this.pathForInputFolder = _pathForInputFolder;
            this.pathForOutputFolder = _pathForOutputFolder;
            this.deleteD3DTXafterImport = _deleteD3DTXafterImport;
            this.deleteDDSafterImport = _deleteDDSafterImport;
            this.importingOfName = _importingOfName;
            this.sortSameString = _sortSameString;
            this.exportRealID = _exportRealID;
            this.unicodeSettings = _unicodeSettings;
            this.encLangdb = _encLangdb;
            this.encDDSonly = _encDDSonly;
            this.encNewLua = _encNewLua;
            this.iOSsupport = _iOSsupport;
            this.customKey = _customKey;
            this.tsvFormat = _tsvFormat;
            this.encKeyIndex = _encKeyIndex;
            this.versionEnc = _versionEnc;
            this.encCustomKey = _encCustomKey;
            this.inputDirPath = _inputDirPath;
            this.archivePath = _archivePath;
            this.encArchive = _encArchive;
            this.encryptLuaInArchive = _encryptLuaInArchive;
            this.compressArchive = _compressArchive;
            this.oldXmode = _oldXmode;
            this.archiveFormat = _archiveFormat;
            this.versionArchiveIndex = _versionArchiveIndex;
            this.swizzleNintendoSwitch = _swizzleNintendoSwitch;
            this.clearMessages = _clearMessages;
            this.newTxtFormat = _newTxtFormat;
            this.changeLangFlags = _changeLangFlags;
            this.ignoreEmptyStrings = _ignoreEmptyStrings;
            this.swizzlePS4 = _swizzlePS4;
            this.swizzleXbox360 = _swizzleXbox360;
            this.swizzlePSVita = _swizzlePSVita;
            this.swizzleNintendoWii = _swizzleNintendoWii;
            this.swizzlePS2 = _swizzlePS2;
            this.languageIndex = _languageIndex;
            this.supportTwdNintendoSwitch = _supportTwdNintendoSwitch;
        }

        public Settings()
        { }
    }
}
