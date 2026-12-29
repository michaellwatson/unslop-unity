using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unslop.UnityBridge;
using Unslop.UnityBridge.Editor.Api;
using Unslop.UnityBridge.Editor.Authentication;
using Unslop.UnityBridge.Editor.Bootstrap;
using Unslop.UnityBridge.Editor.Browser;
using Unslop.UnityBridge.Editor.Diagnostics;
using Unslop.UnityBridge.Editor.Install;
using Unslop.UnityBridge.Editor.Locking;
using Unslop.UnityBridge.Editor.Scale;
using Unslop.UnityBridge.Editor.Services;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unslop.UnityBridge.Editor.UI
{
    public sealed class UnslopBridgeWindow : EditorWindow
    {
        const float AssetRowHeight = 44f;
        const float ThumbnailSize = AssetThumbnailCache.DisplaySizePixels;

        ProjectBindingService _binding;
        IUnslopApiClient _api;
        AssetThumbnailCache _thumbnails;
        Label _authStatus;
        Label _projectStatus;
        Label _correlationStatus;
        Label _messageLabel;
        TextField _apiKeyField;
        TextField _apiBaseField;
        ListView _projectList;
        ListView _assetList;
        ListView _versionList;
        ListView _installedList;
        Label _detailLabel;
        string _thumbnailProjectId;

        ProjectDto[] _projects = Array.Empty<ProjectDto>();
        AssetSummaryDto[] _assets = Array.Empty<AssetSummaryDto>();
        AssetVersionSummaryDto[] _versions = Array.Empty<AssetVersionSummaryDto>();
        bool _busy;

        [MenuItem(BridgePackageInfo.MenuRoot + "/Asset Bridge")]
        public static void Open()
        {
            var window = GetWindow<UnslopBridgeWindow>();
            window.titleContent = new GUIContent(BridgePackageInfo.WindowTitle);
            window.minSize = new Vector2(720, 480);
        }

        void OnEnable()
        {
            _binding = BridgeServices.CreateBindingService();
            RefreshApi();
            EnsureThumbnailCache();
        }

        void OnDisable()
        {
            DisposeThumbnailCache();
        }

        void CreateGUI()
        {
            rootVisualElement.style.paddingLeft = 8;
            rootVisualElement.style.paddingRight = 8;
            rootVisualElement.style.paddingTop = 8;
            rootVisualElement.style.paddingBottom = 8;

            rootVisualElement.Add(BuildStatusBar());
            _messageLabel = new Label(string.Empty);
            _messageLabel.style.whiteSpace = WhiteSpace.Normal;
            _messageLabel.style.marginBottom = 8;
            rootVisualElement.Add(_messageLabel);

            var tabs = new TabView();
            tabs.Add(BuildConnectTab());
            tabs.Add(BuildBrowseTab());
            tabs.Add(BuildInstalledTab());
            rootVisualElement.Add(tabs);

            RefreshStatus();
            RefreshInstalled();
        }

        VisualElement BuildStatusBar()
        {
            var bar = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    justifyContent = Justify.SpaceBetween,
                    marginBottom = 6,
                    paddingBottom = 6,
                    borderBottomWidth = 1,
                    borderBottomColor = new Color(0.25f, 0.25f, 0.25f)
                }
            };
            _authStatus = new Label();
            _projectStatus = new Label();
            _correlationStatus = new Label();
            bar.Add(_authStatus);
            bar.Add(_projectStatus);
            bar.Add(_correlationStatus);
            return bar;
        }

        Tab BuildConnectTab()
        {
            var tab = new Tab("Connect");
            var col = new VisualElement { style = { flexDirection = FlexDirection.Column } };

            _apiBaseField = new TextField("API Base URL")
            {
                value = BridgeServices.Settings.ApiBaseUrl ?? BridgePackageInfo.DefaultApiBaseUrl
            };
            col.Add(_apiBaseField);

            col.Add(new Label("Bridge API key (Library/Unslop/Auth only — never logged or committed):"));
            _apiKeyField = new TextField("API Key") { isPasswordField = true };
            col.Add(_apiKeyField);

            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 6 } };
            row.Add(new Button(OnSaveKey) { text = "Save Key" });
            row.Add(new Button(OnLogout) { text = "Clear / Logout" });
            row.Add(new Button(() => _ = TestConnectionAsync()) { text = "Test Connection" });
            col.Add(row);

            var help = new Label(
                $"Paste usk_… then Test Connection (saves the key automatically). Default API: {BridgePackageInfo.DefaultApiBaseUrl}");
            help.style.marginTop = 10;
            help.style.opacity = 0.75f;
            help.style.whiteSpace = WhiteSpace.Normal;
            col.Add(help);

            col.Add(new Label("Projects (select to bind):") { style = { marginTop = 12, unityFontStyleAndWeight = FontStyle.Bold } });
            _projectList = new ListView
            {
                fixedItemHeight = 22,
                selectionType = SelectionType.Single,
                makeItem = () => new Label(),
                bindItem = (el, i) =>
                {
                    var p = _projects[i];
                    ((Label)el).text = $"{p.name}  ({p.role})  {p.project_id}";
                }
            };
            _projectList.selectedIndicesChanged += selection =>
            {
                var idx = _projectList.selectedIndex;
                if (idx < 0 || idx >= _projects.Length)
                {
                    return;
                }

                try
                {
                    _binding.BindProject(_projects[idx]);
                    ResetThumbnailsForProjectChange(_projects[idx].project_id);
                    SetMessage($"Bound '{_projects[idx].name}'.");
                    RefreshStatus();
                    _ = LoadAssetsAsync();
                }
                catch (Exception ex)
                {
                    BridgeLog.Exception(ex, "Bind project");
                    SetMessage(ex.Message);
                }
            };
            _projectList.style.flexGrow = 1;
            _projectList.style.minHeight = 160;
            col.Add(_projectList);
            tab.Add(col);
            return tab;
        }

        Tab BuildBrowseTab()
        {
            var tab = new Tab("Browse");
            var root = new VisualElement { style = { flexDirection = FlexDirection.Column, flexGrow = 1 } };
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            buttons.Add(new Button(() => _ = LoadProjectsAsync()) { text = "Refresh Projects" });
            buttons.Add(new Button(() => _ = LoadAssetsAsync()) { text = "Refresh Assets" });
            buttons.Add(new Button(() => _ = LoadVersionsForSelectionAsync()) { text = "Refresh Versions" });
            buttons.Add(new Button(() => _ = InstallSelectedAsync()) { text = "Install Selected Version" });
            buttons.Add(new Button(() => _ = CheckUpdatesAsync()) { text = "Check Updates" });
            buttons.Add(new Button(() => _ = AcceptCurrentScaleAsync()) { text = "Accept Current Scale" });
            buttons.Add(new Button(() => _ = SetCanonicalScaleAsync()) { text = "Set Canonical Scale" });
            buttons.Add(new Button(() => _ = ConfirmScaleAsync()) { text = "Confirm Scale" });
            root.Add(buttons);

            var split = new VisualElement { style = { flexDirection = FlexDirection.Row, flexGrow = 1, marginTop = 6 } };
            _assetList = new ListView
            {
                fixedItemHeight = AssetRowHeight,
                selectionType = SelectionType.Single,
                makeItem = MakeAssetRow,
                bindItem = BindAssetRow
            };
            _assetList.selectedIndicesChanged += selection => _ = LoadVersionsForSelectionAsync();
            _assetList.style.width = Length.Percent(50);
            _assetList.style.flexGrow = 1;

            var right = new VisualElement { style = { flexGrow = 1, width = Length.Percent(50), marginLeft = 8 } };
            _versionList = new ListView
            {
                fixedItemHeight = 22,
                selectionType = SelectionType.Single,
                makeItem = MakeVersionRow,
                bindItem = BindVersionRow
            };
            _versionList.selectedIndicesChanged += _ => UpdateDetail();
            _detailLabel = new Label("Select an asset/version.") { style = { whiteSpace = WhiteSpace.Normal, marginTop = 8 } };
            var actionCol = new VisualElement { style = { flexDirection = FlexDirection.Column, marginTop = 8 } };
            actionCol.Add(new Button(() => _ = InstallSelectedAsync()) { text = "Install Selected Version" });
            actionCol.Add(new Button(() => _ = CheckUpdatesAsync()) { text = "Check Updates" });
            actionCol.Add(new Button(() => _ = AcceptCurrentScaleAsync()) { text = "Accept Current Scale" });
            actionCol.Add(new Button(() => _ = SetCanonicalScaleAsync()) { text = "Set Canonical Scale" });
            actionCol.Add(new Button(() => _ = ConfirmScaleAsync()) { text = "Confirm Scale" });
            right.Add(_versionList);
            right.Add(_detailLabel);
            right.Add(actionCol);

            split.Add(_assetList);
            split.Add(right);
            root.Add(split);
            tab.Add(root);
            return tab;
        }

        Tab BuildInstalledTab()
        {
            var tab = new Tab("Installed");
            var col = new VisualElement { style = { flexDirection = FlexDirection.Column, flexGrow = 1 } };
            col.Add(new Button(RefreshInstalled) { text = "Refresh Lock File" });
            _installedList = new ListView
            {
                fixedItemHeight = 40,
                makeItem = () => new Label(),
                bindItem = (el, i) =>
                {
                    var items = _installedList.itemsSource as List<string>;
                    ((Label)el).text = items != null && i < items.Count ? items[i] : string.Empty;
                }
            };
            _installedList.style.flexGrow = 1;
            _installedList.style.minHeight = 240;
            col.Add(_installedList);
            tab.Add(col);
            return tab;
        }

        void OnSaveKey()
        {
            try
            {
                if (!TryPersistKeyFromField(requireFieldValue: true, out var error))
                {
                    SetMessage(error);
                    return;
                }

                _apiKeyField.value = string.Empty;
                RefreshApi();
                RefreshStatus();
                SetMessage("API key saved to local Library store. Click Test Connection to list projects.");
                BridgeLog.Info("Bridge API key saved.");
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "Save API key");
                SetMessage(ex.Message);
            }
        }

        /// <summary>
        /// Persist API base + optional key typed in the field. Test Connection must save first —
        /// the API client only reads the Library store, not the TextField.
        /// </summary>
        bool TryPersistKeyFromField(bool requireFieldValue, out string error)
        {
            error = null;
            PersistApiBaseFromField();
            var key = _apiKeyField?.value?.Trim();
            if (string.IsNullOrEmpty(key))
            {
                if (requireFieldValue)
                {
                    error = "Enter an API key starting with usk_.";
                    return false;
                }

                return true;
            }

            _binding.SaveApiKey(key);
            return true;
        }

        async Task TestConnectionAsync()
        {
            try
            {
                // Always take the field value if present — users expect "paste then test" to work.
                if (!TryPersistKeyFromField(requireFieldValue: false, out var persistError))
                {
                    SetMessage(persistError);
                    return;
                }

                if (!_binding.IsAuthenticated)
                {
                    SetMessage("Paste a Bridge API key starting with usk_, then click Test Connection.");
                    RefreshStatus();
                    return;
                }

                // Clear the field only after we know a key is stored (security).
                if (!string.IsNullOrEmpty(_apiKeyField?.value))
                {
                    _apiKeyField.value = string.Empty;
                }

                await LoadProjectsAsync();
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "Test connection");
                SetMessage(ex.Message);
            }
        }

        void OnLogout()
        {
            _binding.Logout();
            _apiKeyField.value = string.Empty;
            _projects = Array.Empty<ProjectDto>();
            _assets = Array.Empty<AssetSummaryDto>();
            _versions = Array.Empty<AssetVersionSummaryDto>();
            ClearThumbnails();
            if (_projectList != null)
            {
                _projectList.itemsSource = _projects;
                _projectList.RefreshItems();
            }

            if (_assetList != null)
            {
                _assetList.itemsSource = _assets;
                _assetList.RefreshItems();
            }

            if (_versionList != null)
            {
                _versionList.itemsSource = _versions;
                _versionList.RefreshItems();
            }

            RefreshStatus();
            RefreshInstalled();
            SetMessage("Logged out. API key cleared.");
        }

        void PersistApiBaseFromField()
        {
            var settings = BridgeServices.Settings;
            var url = string.IsNullOrWhiteSpace(_apiBaseField?.value)
                ? BridgePackageInfo.DefaultApiBaseUrl
                : _apiBaseField.value.TrimEnd('/');
            settings.ApiBaseUrl = url;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }

        void RefreshApi()
        {
            _api = BridgeServices.CreateApiClient();
        }

        VisualElement MakeAssetRow()
        {
            var row = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.Center,
                    paddingLeft = 2,
                    paddingRight = 2,
                    overflow = Overflow.Hidden,
                    minWidth = 0
                }
            };

            var thumb = new Image
            {
                name = "asset-thumb",
                scaleMode = ScaleMode.ScaleToFit
            };
            thumb.style.width = ThumbnailSize;
            thumb.style.height = ThumbnailSize;
            thumb.style.flexShrink = 0;
            thumb.style.marginRight = 8;
            thumb.style.backgroundColor = new Color(0.2f, 0.2f, 0.2f, 1f);
            row.Add(thumb);

            var textCol = new VisualElement
            {
                name = "asset-text",
                style =
                {
                    flexDirection = FlexDirection.Column,
                    flexGrow = 1,
                    flexShrink = 1,
                    minWidth = 0,
                    overflow = Overflow.Hidden,
                    justifyContent = Justify.Center
                }
            };
            textCol.Add(MakeEllipsisLabel("asset-name", flexGrow: false));
            textCol.Add(MakeEllipsisLabel("asset-details", flexGrow: false));
            row.Add(textCol);
            return row;
        }

        void BindAssetRow(VisualElement el, int i)
        {
            if (i < 0 || i >= _assets.Length)
            {
                return;
            }

            var a = _assets[i];
            var thumb = el.Q<Image>("asset-thumb");
            var nameLabel = el.Q<Label>("asset-name");
            var detailsLabel = el.Q<Label>("asset-details");
            var hasRecommended = !string.IsNullOrEmpty(a.recommended_version_id);
            if (nameLabel != null)
            {
                nameLabel.text = a.display_name ?? string.Empty;
            }

            if (detailsLabel != null)
            {
                detailsLabel.text = hasRecommended
                    ? (a.lifecycle ?? string.Empty)
                    : $"{a.lifecycle} | no recommended version";
            }

            el.tooltip =
                $"{a.display_name}\n{a.lifecycle} | api={a.api_available} | recommended_version_id={(hasRecommended ? a.recommended_version_id : "null")}";

            if (thumb != null)
            {
                EnsureThumbnailCache();
                thumb.image = _thumbnails.GetOrRequest(a.asset_id, a.thumbnail_url);
            }
        }

        VisualElement MakeVersionRow()
        {
            var label = MakeEllipsisLabel("version-label", flexGrow: true);
            label.style.height = Length.Percent(100);
            return label;
        }

        void BindVersionRow(VisualElement el, int i)
        {
            if (i < 0 || i >= _versions.Length)
            {
                return;
            }

            var v = _versions[i];
            var recommendedId = SelectedRecommendedVersionId();
            var label = el as Label ?? el.Q<Label>("version-label");
            if (label == null)
            {
                return;
            }

            label.text = AssetVersionDisplay.FormatListItem(v, recommendedId);
            label.tooltip = AssetVersionDisplay.FormatListTooltip(v, recommendedId);
        }

        static Label MakeEllipsisLabel(string name, bool flexGrow)
        {
            var label = new Label
            {
                name = name,
                style =
                {
                    flexShrink = 1,
                    minWidth = 0,
                    overflow = Overflow.Hidden,
                    textOverflow = TextOverflow.Ellipsis,
                    whiteSpace = WhiteSpace.NoWrap,
                    unityTextAlign = TextAnchor.MiddleLeft
                }
            };
            if (flexGrow)
            {
                label.style.flexGrow = 1;
            }

            return label;
        }

        void EnsureThumbnailCache()
        {
            if (_thumbnails != null)
            {
                return;
            }

            _thumbnails = new AssetThumbnailCache(() => _api ?? BridgeServices.CreateApiClient(), OnThumbnailArrived);
            _thumbnailProjectId = _binding?.BoundProjectId;
        }

        void OnThumbnailArrived()
        {
            // Defer refresh so we never re-enter ListView.bindItem from a fetch completion.
            EditorApplication.delayCall += () =>
            {
                if (_assetList == null || _thumbnails == null)
                {
                    return;
                }

                _assetList.RefreshItems();
                Repaint();
            };
        }

        void ResetThumbnailsForProjectChange(string projectId)
        {
            EnsureThumbnailCache();
            if (string.Equals(_thumbnailProjectId, projectId, StringComparison.Ordinal))
            {
                return;
            }

            _thumbnails.Clear();
            _thumbnailProjectId = projectId;
        }

        void ClearThumbnails()
        {
            _thumbnailProjectId = null;
            _thumbnails?.Clear();
        }

        void DisposeThumbnailCache()
        {
            _thumbnailProjectId = null;
            _thumbnails?.Dispose();
            _thumbnails = null;
        }

        void RefreshStatus()
        {
            if (_authStatus == null)
            {
                return;
            }

            var auth = !_binding.IsAuthenticated
                ? "Auth: signed out"
                : _binding.NeedsReauthentication
                    ? "Auth: key rejected (recoverable)"
                    : "Auth: key present";
            _authStatus.text = auth;
            _projectStatus.text = string.IsNullOrEmpty(_binding.BoundProjectId)
                ? "Project: (none)"
                : $"Project: {_binding.BoundProjectName} ({_binding.BoundProjectId})";
            var corr = _api?.LastCorrelationId ?? _binding.LastCorrelationId;
            _correlationStatus.text = string.IsNullOrEmpty(corr) ? "Correlation: —" : $"Correlation: {corr}";
        }

        void RefreshInstalled()
        {
            if (_installedList == null)
            {
                return;
            }

            var settings = BridgeServices.Settings;
            var lockFile = LockFileService.LoadOrCreate(settings.BoundProjectId, settings.Environment);
            var lines = lockFile.assets.Select(kv =>
            {
                var name = string.IsNullOrWhiteSpace(kv.Value.display_name) ? kv.Key : kv.Value.display_name;
                return $"{name}\nid={ShortId(kv.Key)}  version={ShortId(kv.Value.installed_version_id)}  physical={ShortId(kv.Value.physical_spec_id)}";
            }).ToList();
            if (lines.Count == 0)
            {
                lines.Add("No installed assets in Unslop.lock.json yet.");
            }

            _installedList.itemsSource = lines;
            _installedList.RefreshItems();
        }

        static string ShortId(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return "—";
            }

            return id.Length <= 12 ? id : id.Substring(0, 8) + "…" + id.Substring(id.Length - 4);
        }

        async Task LoadProjectsAsync()
        {
            if (!BeginBusy("Loading projects…"))
            {
                return;
            }

            try
            {
                // Refresh Projects on Browse should also pick up a newly typed key.
                TryPersistKeyFromField(requireFieldValue: false, out _);
                if (!_binding.IsAuthenticated)
                {
                    SetMessage("No API key saved. Paste usk_… on Connect and click Test Connection.");
                    RefreshStatus();
                    return;
                }

                RefreshApi();
                _binding = BridgeServices.CreateBindingService();
                var projects = await CursorPagination.FetchAllAsync(
                    (cursor, limit, ct) => _binding.ListProjectsAsync(cursor, limit, ct)).ConfigureAwait(true);
                await ContinueOnMainThread(() =>
                {
                    if (_binding.NeedsReauthentication)
                    {
                        // Auth failed mid-catalogue: do not present a partial project list as complete.
                        _projects = Array.Empty<ProjectDto>();
                        _projectList.itemsSource = _projects;
                        _projectList.RefreshItems();
                        SetMessage(_binding.LastError ?? "Authorization failed. Re-paste the key and Test Connection again.");
                        RefreshStatus();
                        return;
                    }

                    _projects = projects?.ToArray() ?? Array.Empty<ProjectDto>();
                    _projectList.itemsSource = _projects;
                    _projectList.RefreshItems();
                    if (_projects.Length == 0)
                    {
                        SetMessage("Connected, but no projects were returned for this key.");
                    }
                    else
                    {
                        SetMessage($"Connected — loaded {_projects.Length} project(s). Select one to bind.");
                    }

                    RefreshStatus();
                });
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "List projects");
                await ContinueOnMainThread(() => SetMessage(BridgeLog.Redact(ex.Message)));
            }
            finally
            {
                EndBusy();
            }
        }

        async Task LoadAssetsAsync()
        {
            if (!BeginBusy("Loading assets…"))
            {
                return;
            }

            try
            {
                var projectId = _binding.BoundProjectId;
                if (string.IsNullOrEmpty(projectId))
                {
                    SetMessage("Bind a project first (Connect tab).");
                    return;
                }

                PersistApiBaseFromField();
                RefreshApi();
                EnsureThumbnailCache();
                ResetThumbnailsForProjectChange(projectId);
                var assets = await CursorPagination.FetchAllAsync(
                    (cursor, limit, ct) => _api.ListProjectAssetsAsync(projectId, cursor, limit, ct)).ConfigureAwait(true);
                await ContinueOnMainThread(() =>
                {
                    _assets = assets?.ToArray() ?? Array.Empty<AssetSummaryDto>();
                    _assetList.itemsSource = _assets;
                    _assetList.RefreshItems();
                    _versions = Array.Empty<AssetVersionSummaryDto>();
                    _versionList.itemsSource = _versions;
                    _versionList.RefreshItems();
                    SetMessage($"Loaded {_assets.Length} asset(s).");
                    RefreshStatus();
                });
            }
            catch (UnslopApiException ex) when (ex.IsUnauthorized)
            {
                await ContinueOnMainThread(() =>
                {
                    SetMessage("Authorization failed or was revoked. Update the API key on Connect.");
                    RefreshStatus();
                });
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "List assets");
                await ContinueOnMainThread(() => SetMessage(BridgeLog.Redact(ex.Message)));
            }
            finally
            {
                EndBusy();
            }
        }

        async Task LoadVersionsForSelectionAsync()
        {
            var idx = _assetList?.selectedIndex ?? -1;
            if (idx < 0 || idx >= _assets.Length)
            {
                return;
            }

            if (!BeginBusy("Loading versions…"))
            {
                return;
            }

            try
            {
                RefreshApi();
                var asset = _assets[idx];
                var versions = await CursorPagination.FetchAllAsync(
                    (cursor, limit, ct) => _api.ListAssetVersionsAsync(asset.asset_id, cursor, limit, ct)).ConfigureAwait(true);
                await ContinueOnMainThread(() =>
                {
                    _versions = versions?.ToArray() ?? Array.Empty<AssetVersionSummaryDto>();
                    _versionList.itemsSource = _versions;
                    _versionList.RefreshItems();
                    if (_versions.Length == 0)
                    {
                        _detailLabel.text = $"{asset.display_name}\nNo published versions.";
                    }
                    else
                    {
                        UpdateDetail();
                    }

                    SetMessage($"Loaded {_versions.Length} version(s).");
                    RefreshStatus();
                });
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "List versions");
                await ContinueOnMainThread(() => SetMessage(BridgeLog.Redact(ex.Message)));
            }
            finally
            {
                EndBusy();
            }
        }

        void UpdateDetail()
        {
            var aIdx = _assetList.selectedIndex;
            var vIdx = _versionList.selectedIndex;
            if (aIdx < 0 || aIdx >= _assets.Length)
            {
                return;
            }

            var asset = _assets[aIdx];
            if (vIdx < 0 || vIdx >= _versions.Length)
            {
                _detailLabel.text = $"{asset.display_name}\nrecommended={asset.recommended_version_id ?? "null"}\nphysical_spec={asset.current_physical_spec_id ?? "null"}";
                return;
            }

            var v = _versions[vIdx];
            _detailLabel.text =
                $"{asset.display_name}\n{AssetVersionDisplay.FormatDetailHeader(v, asset.recommended_version_id)}\n{v.asset_version_id}\nmanifest={v.manifest_sha256}\npipeline={v.pipeline_origin}\npublished={v.published_at}";
        }

        string SelectedRecommendedVersionId()
        {
            var aIdx = _assetList != null ? _assetList.selectedIndex : -1;
            if (aIdx < 0 || aIdx >= _assets.Length)
            {
                return null;
            }

            return _assets[aIdx].recommended_version_id;
        }

        async Task InstallSelectedAsync()
        {
            if (!BeginBusy("Installing…"))
            {
                return;
            }

            try
            {
                var aIdx = _assetList.selectedIndex;
                var vIdx = _versionList.selectedIndex;
                if (aIdx < 0 || aIdx >= _assets.Length)
                {
                    SetMessage("Select an asset first.");
                    return;
                }

                var asset = _assets[aIdx];
                var versionId = vIdx >= 0 && vIdx < _versions.Length
                    ? _versions[vIdx].asset_version_id
                    : asset.recommended_version_id;
                if (string.IsNullOrEmpty(versionId))
                {
                    SetMessage("No version selected or recommended.");
                    return;
                }

                if (!EditorUtility.DisplayDialog("Unslop", $"Install {asset.display_name}\nversion {versionId}?", "Install", "Cancel"))
                {
                    return;
                }

                RefreshApi();
                var progress = new Progress<string>(SetMessage);
                await new AssetInstallService(_api).InstallAsync(asset.asset_id, versionId, progress);
                await ContinueOnMainThread(() =>
                {
                    RefreshInstalled();
                    SetMessage("Install completed.");
                    EditorUtility.DisplayDialog("Unslop", "Install completed.", "OK");
                });
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "Install");
                await ContinueOnMainThread(() =>
                {
                    SetMessage(BridgeLog.Redact(ex.Message));
                    EditorUtility.DisplayDialog("Unslop", BridgeLog.Redact(ex.Message), "OK");
                });
            }
            finally
            {
                EndBusy();
            }
        }

        async Task CheckUpdatesAsync()
        {
            if (!BeginBusy("Checking updates…"))
            {
                return;
            }

            try
            {
                RefreshApi();
                var progress = new Progress<string>(SetMessage);
                var result = await new UpdateCheckService(_api).CheckInstalledAsync(progress);
                await ContinueOnMainThread(() =>
                {
                    var updates = result.Candidates.Where(c => c.HasUpdate).ToList();
                    if (updates.Count == 0)
                    {
                        SetMessage($"Update check OK — no updates ({result.Candidates.Count} asset(s)).");
                    }
                    else
                    {
                        var summary = string.Join("\n", updates.Select(u =>
                            $"{u.AssetId}: {u.InstalledVersionId} → {u.RecommendedVersionId} ({u.UpdateStatus})"));
                        SetMessage($"{updates.Count} update(s) available.\n{summary}");
                        EditorUtility.DisplayDialog("Unslop Updates", summary, "OK");
                    }

                    RefreshStatus();
                });
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "Check updates");
                await ContinueOnMainThread(() => SetMessage(BridgeLog.Redact(ex.Message)));
            }
            finally
            {
                EndBusy();
            }
        }

        async Task AcceptCurrentScaleAsync()
        {
            await WriteCanonicalScaleAsync(acceptCurrent: true);
        }

        async Task SetCanonicalScaleAsync()
        {
            await WriteCanonicalScaleAsync(acceptCurrent: false);
        }

        async Task WriteCanonicalScaleAsync(bool acceptCurrent)
        {
            var wrapper = ResolveSelectedWrapper();
            if (wrapper == null)
            {
                SetMessage("Select an Unslop wrapper GameObject (with UnslopAssetReference) in the scene or Project.");
                return;
            }

            if (acceptCurrent && !CanonicalScaleService.ConfirmAcceptCurrentScale(wrapper))
            {
                return;
            }

            if (!BeginBusy(acceptCurrent ? "Accepting current scale…" : "Setting canonical scale…"))
            {
                return;
            }

            try
            {
                RefreshApi();
                var service = new CanonicalScaleService(_api);
                var result = acceptCurrent
                    ? await service.AcceptCurrentScaleAsync(wrapper)
                    : await service.SetCurrentSizeAsCanonicalAsync(wrapper);
                await ContinueOnMainThread(() =>
                {
                    SetMessage(result.Message);
                    if (result.Conflict412)
                    {
                        EditorUtility.DisplayDialog("Unslop", result.Message, "OK");
                    }
                    else
                    {
                        EditorUtility.DisplayDialog(
                            "Unslop",
                            $"{result.Message}\nMeasured: {result.MeasuredMetres}",
                            "OK");
                    }

                    RefreshInstalled();
                });
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, acceptCurrent ? "Accept current scale" : "Set canonical scale");
                await ContinueOnMainThread(() => SetMessage(BridgeLog.Redact(ex.Message)));
            }
            finally
            {
                EndBusy();
            }
        }

        async Task ConfirmScaleAsync()
        {
            var wrapper = ResolveSelectedWrapper();
            if (wrapper == null)
            {
                SetMessage("Select an Unslop wrapper GameObject (with UnslopAssetReference) in the scene or Project.");
                return;
            }

            if (!BeginBusy("Confirming scale…"))
            {
                return;
            }

            try
            {
                RefreshApi();
                var result = await new ScaleConfirmationService(_api).ConfirmAsync(wrapper);
                await ContinueOnMainThread(() =>
                {
                    SetMessage($"{result.BadgeLabel} — {result.Message}");
                    EditorUtility.DisplayDialog("Unslop", $"{result.BadgeLabel}\n{result.Message}", "OK");
                });
            }
            catch (Exception ex)
            {
                BridgeLog.Exception(ex, "Confirm scale");
                await ContinueOnMainThread(() => SetMessage(BridgeLog.Redact(ex.Message)));
            }
            finally
            {
                EndBusy();
            }
        }

        static GameObject ResolveSelectedWrapper()
        {
            var go = Selection.activeGameObject;
            if (go != null
                && (go.GetComponent<UnslopAssetReference>() != null
                    || go.GetComponentInChildren<UnslopAssetReference>() != null
                    || go.GetComponentInParent<UnslopAssetReference>() != null))
            {
                var reference = go.GetComponent<UnslopAssetReference>()
                                ?? go.GetComponentInParent<UnslopAssetReference>()
                                ?? go.GetComponentInChildren<UnslopAssetReference>();
                return reference != null ? reference.gameObject : go;
            }

            if (Selection.activeObject is GameObject prefab
                && prefab.GetComponent<UnslopAssetReference>() != null)
            {
                return prefab;
            }

            return null;
        }

        void SetMessage(string message)
        {
            if (_messageLabel != null)
            {
                _messageLabel.text = message ?? string.Empty;
            }
        }

        bool BeginBusy(string message)
        {
            if (_busy)
            {
                SetMessage("Please wait for the current request to finish.");
                return false;
            }

            _busy = true;
            SetMessage(message);
            return true;
        }

        void EndBusy()
        {
            _busy = false;
            EditorApplication.delayCall += RefreshStatus;
        }

        static Task ContinueOnMainThread(Action action)
        {
            var tcs = new TaskCompletionSource<bool>();
            EditorApplication.delayCall += () =>
            {
                try
                {
                    action();
                    tcs.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            };
            return tcs.Task;
        }
    }
}
