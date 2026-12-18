using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SpaceCompany.Core.Geo;

namespace SpaceCompany.Core.World
{
    using Math = System.Math;

    /// <summary>A closed outline or open line as parallel latitude/longitude arrays, in degrees.</summary>
    public sealed class GeoLine
    {
        public GeoLine(double[] latitudes, double[] longitudes)
        {
            Latitudes = latitudes;
            Longitudes = longitudes;
        }

        public double[] Latitudes { get; }
        public double[] Longitudes { get; }
        public int Count => Latitudes.Length;
    }

    /// <summary>A country or territory from Natural Earth's admin-0 map (public domain).</summary>
    public sealed class Country
    {
        private double _minLat = double.MaxValue, _maxLat = double.MinValue, _minLon = double.MaxValue, _maxLon = double.MinValue;

        internal Country(string name, string isoA3, string isoA2, string sovereign, string continent, string subregion,
            long population, long gdpMillionsUsd, GeodeticPosition labelPoint, List<GeoLine> rings)
        {
            Name = name;
            IsoA3 = isoA3;
            IsoA2 = isoA2;
            Sovereign = sovereign;
            Continent = continent;
            Subregion = subregion;
            Population = population;
            GdpMillionsUsd = gdpMillionsUsd;
            LabelPoint = labelPoint;
            Rings = rings;
            foreach (var ring in rings)
            {
                for (int i = 0; i < ring.Count; i++)
                {
                    _minLat = Math.Min(_minLat, ring.Latitudes[i]);
                    _maxLat = Math.Max(_maxLat, ring.Latitudes[i]);
                    _minLon = Math.Min(_minLon, ring.Longitudes[i]);
                    _maxLon = Math.Max(_maxLon, ring.Longitudes[i]);
                }
            }
        }

        public string Name { get; }
        public string IsoA3 { get; }
        public string IsoA2 { get; }
        /// <summary>The state the territory belongs to (same as Name for most countries).</summary>
        public string Sovereign { get; }
        public string Continent { get; }
        public string Subregion { get; }
        public long Population { get; }
        public long GdpMillionsUsd { get; }
        /// <summary>A good spot for the country's name on a map.</summary>
        public GeodeticPosition LabelPoint { get; }
        /// <summary>Outlines: outer edges and holes, all closed.</summary>
        public IReadOnlyList<GeoLine> Rings { get; }

        /// <summary>True if the point lies inside the country (even-odd rule, so holes work).</summary>
        public bool Contains(double latDeg, double lonDeg)
        {
            if (latDeg < _minLat || latDeg > _maxLat || lonDeg < _minLon || lonDeg > _maxLon) return false;
            bool inside = false;
            foreach (var ring in Rings)
            {
                var lat = ring.Latitudes;
                var lon = ring.Longitudes;
                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                {
                    if ((lat[i] > latDeg) != (lat[j] > latDeg) &&
                        lonDeg < (lon[j] - lon[i]) * (latDeg - lat[i]) / (lat[j] - lat[i]) + lon[i])
                    {
                        inside = !inside;
                    }
                }
            }
            return inside;
        }

        public override string ToString() => Name;
    }

    /// <summary>A town or city from Natural Earth's populated places.</summary>
    public sealed class City
    {
        public City(string name, string country, string isoA2, int population, bool isCapital, GeodeticPosition position)
        {
            Name = name;
            Country = country;
            IsoA2 = isoA2;
            Population = population;
            IsCapital = isCapital;
            Position = position;
        }

        public string Name { get; }
        public string Country { get; }
        public string IsoA2 { get; }
        public int Population { get; }
        public bool IsCapital { get; }
        public GeodeticPosition Position { get; }

        public override string ToString() => $"{Name}, {Country}";
    }

    /// <summary>Every country, for lookups like "which country is this point in?".</summary>
    public sealed class CountryAtlas
    {
        private readonly List<Country> _countries;

        private CountryAtlas(List<Country> countries) => _countries = countries;

        public IReadOnlyList<Country> All => _countries;

        public Country Find(double latDeg, double lonDeg)
        {
            foreach (var c in _countries) if (c.Contains(latDeg, lonDeg)) return c;
            return null;
        }

        public Country Find(GeodeticPosition position) => Find(position.LatitudeDeg, position.LongitudeDeg);

        public Country ByIsoA3(string iso)
        {
            foreach (var c in _countries) if (c.IsoA3 == iso) return c;
            return null;
        }

        public static CountryAtlas Load(byte[] data)
        {
            using var r = WorldData.Open(data, "SCC1", out int count);
            var countries = new List<Country>(count);
            for (int i = 0; i < count; i++)
            {
                string name = WorldData.ReadString(r), iso3 = WorldData.ReadString(r), iso2 = WorldData.ReadString(r);
                string sovereign = WorldData.ReadString(r), continent = WorldData.ReadString(r), subregion = WorldData.ReadString(r);
                long population = r.ReadInt64(), gdp = r.ReadInt64();
                var label = WorldData.ReadPoint(r);
                int ringCount = r.ReadInt32();
                var rings = new List<GeoLine>(ringCount);
                for (int k = 0; k < ringCount; k++) rings.Add(WorldData.ReadLine(r));
                countries.Add(new Country(name, iso3, iso2, sovereign, continent, subregion, population, gdp, label, rings));
            }
            return new CountryAtlas(countries);
        }
    }

    /// <summary>Towns and cities, largest first.</summary>
    public sealed class CityCatalog
    {
        private readonly List<City> _cities;

        private CityCatalog(List<City> cities) => _cities = cities;

        public IReadOnlyList<City> All => _cities;

        /// <summary>The closest city within a distance, or null.</summary>
        public City Nearest(GeodeticPosition position, double maxDistanceM = double.MaxValue)
        {
            City best = null;
            double bestDistance = maxDistanceM;
            foreach (var city in _cities)
            {
                double d = GreatCircle.DistanceM(position, city.Position);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = city;
                }
            }
            return best;
        }

        public static CityCatalog Load(byte[] data)
        {
            using var r = WorldData.Open(data, "SCT1", out int count);
            var cities = new List<City>(count);
            for (int i = 0; i < count; i++)
            {
                string name = WorldData.ReadString(r), country = WorldData.ReadString(r), iso2 = WorldData.ReadString(r);
                int population = r.ReadInt32();
                byte flags = r.ReadByte();
                var position = WorldData.ReadPoint(r);
                cities.Add(new City(name, country, iso2, population, (flags & 1) != 0, position));
            }
            return new CityCatalog(cities);
        }
    }

    /// <summary>Readers for the packed Natural Earth files (see Tools/pack_natural_earth.py).</summary>
    public static class WorldData
    {
        private const double Scale = 100_000;

        /// <summary>Land borders between countries, as open lines.</summary>
        public static List<GeoLine> LoadBorders(byte[] data)
        {
            using var r = Open(data, "SCB1", out int count);
            var lines = new List<GeoLine>(count);
            for (int i = 0; i < count; i++) lines.Add(ReadLine(r));
            return lines;
        }

        internal static BinaryReader Open(byte[] data, string magic, out int count)
        {
            if (data == null || data.Length < 8) throw new InvalidDataException("World data file is empty.");
            var r = new BinaryReader(new MemoryStream(data, false), Encoding.UTF8);
            string found = Encoding.ASCII.GetString(r.ReadBytes(4));
            if (found != magic) throw new InvalidDataException($"Expected a {magic} world data file but found {found}.");
            count = r.ReadInt32();
            return r;
        }

        internal static string ReadString(BinaryReader r)
        {
            int length = r.ReadUInt16();
            return length == 0 ? "" : Encoding.UTF8.GetString(r.ReadBytes(length));
        }

        internal static GeodeticPosition ReadPoint(BinaryReader r)
        {
            double lat = r.ReadInt32() / Scale;
            double lon = r.ReadInt32() / Scale;
            return new GeodeticPosition(lat, lon);
        }

        internal static GeoLine ReadLine(BinaryReader r)
        {
            int n = r.ReadInt32();
            var lat = new double[n];
            var lon = new double[n];
            for (int i = 0; i < n; i++)
            {
                lat[i] = r.ReadInt32() / Scale;
                lon[i] = r.ReadInt32() / Scale;
            }
            return new GeoLine(lat, lon);
        }
    }
}
