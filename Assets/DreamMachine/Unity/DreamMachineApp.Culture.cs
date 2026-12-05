using System;
using System.IO;
using DreamMachine.Libraries;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        int _shelfCursor;
        bool _shelfVisible;
        Sim.HouseholdLife _catalogHome;

        void ToggleShelfStudy()
        {
            if (!_researchPresentation || _babies.Count == 0) return;
            LoadShelf();
            var state = _babies[_focus].State;
            state.Culture = state.Culture == null ? new CulturalStudy() : null;
            RefreshLife();
        }

        void NextShelfTitle()
        {
            if (!_researchPresentation) return;
            LoadShelf();
            _shelfCursor = (_shelfCursor + 1) % _sim.Home.LibraryShelf.Items.Count;
            RefreshLife();
        }

        void OpenShelfFile()
        {
            if (!_researchPresentation || !_shelfVisible) return;
            var items = _sim.Home.LibraryShelf.Items;
            string path = items[_shelfCursor % items.Count].LocalPath;
            if (path != null) Application.OpenURL(new Uri(path).AbsoluteUri);
        }

        void LoadShelf()
        {
            _shelfVisible = true;
            EnsureShelfCatalog();
        }

        void EnsureShelfCatalog()
        {
            if (_sim.Home == null || _catalogHome == _sim.Home) return;
            _catalogHome = _sim.Home;
            _shelfCursor = 0;
            try
            {
                _catalogHome.LibraryShelf.ReadLocalCatalog(Path.Combine(Application.persistentDataPath, "education"));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                FormatException or ArgumentException or System.Collections.Generic.KeyNotFoundException)
            {
                Debug.LogWarning($"Library I catalog: {error.Message}", this);
            }
        }
    }
}
