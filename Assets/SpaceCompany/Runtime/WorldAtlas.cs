using System;
using System.Collections.Generic;
using SpaceCompany.Core.World;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Country shapes, land borders and cities from Natural Earth (public domain), loaded once
    /// from Resources/SpaceCompanyData. Each property is null if its file is missing.
    /// </summary>
    public static class WorldAtlas
    {
        private static CountryAtlas _countries;
        private static CityCatalog _cities;
        private static List<GeoLine> _borders;
        private static bool _countriesTried, _citiesTried, _bordersTried;

        public static CountryAtlas Countries
        {
            get
            {
                if (!_countriesTried)
                {
                    _countriesTried = true;
                    _countries = Load("countries", CountryAtlas.Load);
                }
                return _countries;
            }
        }

        public static CityCatalog Cities
        {
            get
            {
                if (!_citiesTried)
                {
                    _citiesTried = true;
                    _cities = Load("cities", CityCatalog.Load);
                }
                return _cities;
            }
        }

        public static List<GeoLine> Borders
        {
            get
            {
                if (!_bordersTried)
                {
                    _bordersTried = true;
                    _borders = Load("borders", WorldData.LoadBorders);
                }
                return _borders;
            }
        }

        private static T Load<T>(string name, Func<byte[], T> parse) where T : class
        {
            var asset = Resources.Load<TextAsset>("SpaceCompanyData/" + name);
            if (asset == null)
            {
                Debug.LogError($"Space Company: missing Resources/SpaceCompanyData/{name}.bytes");
                return null;
            }
            try
            {
                return parse(asset.bytes);
            }
            catch (Exception e)
            {
                Debug.LogError($"Space Company: could not read {name}.bytes: {e.Message}");
                return null;
            }
            finally
            {
                Resources.UnloadAsset(asset);
            }
        }
    }
}
