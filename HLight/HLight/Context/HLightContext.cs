using MySql.Data.MySqlClient;
using System;
using System.Configuration;

namespace HLight.Context
{
    public sealed class HLightContext : IDisposable
    {
        /// <summary>
        /// Clé de la chaîne de connexion dans Database.config (appSettings).
        /// </summary>
        public const string ConnectionStringKey = "HLightDb";

        public MySqlConnection Connection
        {
            get
            {
                if (_connection.State == System.Data.ConnectionState.Closed)
                {
                    if (_connection.IsDisposed)
                    {
                        _connection = new MySqlConnection(_connectionString);
                    }
                    _connection.Open();
                }
                return _connection;
            }
        }
        private MySqlConnection _connection;
        private readonly string _connectionString;

        public HLightContext()
        {
            _connectionString = ReadConnectionString();
            if (string.IsNullOrWhiteSpace(_connectionString))
            {
                throw new InvalidOperationException(MissingConfigurationMessage);
            }
            _connection = new MySqlConnection(_connectionString);
        }

        /// <summary>
        /// Indique si la chaîne de connexion est présente dans Database.config.
        /// </summary>
        public static bool IsConfigured => !string.IsNullOrWhiteSpace(ReadConnectionString());

        public static string MissingConfigurationMessage =>
            "La connexion à la base de données n'est pas configurée.\n\n" +
            "Copiez \"Database.example.config\" en \"Database.config\" dans le dossier du projet HLight, " +
            "renseignez l'utilisateur et le mot de passe MySQL, puis recompilez.";

        private static string ReadConnectionString()
        {
            return ConfigurationManager.AppSettings[ConnectionStringKey];
        }

        private static HLightContext _instance;

        public static HLightContext GetInstance()
        {
            if (_instance == null)
            {
                _instance = new HLightContext();
            }
            return _instance;
        }

        public void Dispose()
        {
            if (_connection != null)
            {
                _connection.Dispose();
                _connection = null;
            }
        }
    }
}
