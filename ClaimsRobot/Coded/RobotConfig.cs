#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ClaimsRobot
{
    /// <summary>
    /// Turns the Settings sheet into absolute paths and refuses a half-configured API run.
    /// There are no secrets in this dictionary. The API base URL is a placeholder until you edit it.
    /// </summary>
    public static class RobotConfig
    {
        public static readonly string[] RequiredKeys =
        {
            "SubmissionMode",
            "ApiBaseUrl",
            "MaxRetryNumber",
            "MaxConsecutiveSystemExceptions",
            "InputFile",
            "InputSheet",
            "OutputFile",
            "OutputSheet",
            "QueueFile",
            "EvidenceDirectory",
            "LegacyFormRelativePath",
            "StatusPollAttempts",
            "StatusPollIntervalSeconds"
        };

        public static void Apply(IDictionary<string, string> settings, string projectFolder)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (string.IsNullOrWhiteSpace(projectFolder))
            {
                throw new InvalidOperationException("The project folder is empty. Run the process from UiPath Studio so the working directory is the project folder.");
            }

            foreach (var key in RequiredKeys)
            {
                if (!settings.ContainsKey(key) || string.IsNullOrWhiteSpace(settings[key]))
                {
                    throw new InvalidOperationException("Config.xlsx is missing a value for '" + key + "' on the Settings sheet.");
                }
            }

            RequireInt(settings, "MaxRetryNumber");
            RequireInt(settings, "MaxConsecutiveSystemExceptions");
            RequireInt(settings, "StatusPollAttempts");
            RequireInt(settings, "StatusPollIntervalSeconds");

            var mode = settings["SubmissionMode"].Trim();
            var usesForm = UsesForm(mode);
            var usesApi = UsesApi(mode);
            if (!usesForm && !usesApi)
            {
                throw new InvalidOperationException(
                    "SubmissionMode must be LegacyForm, Api, or Both. The workbook has '" + mode + "'.");
            }

            settings["SubmissionMode"] = CanonicalMode(mode);
            settings["ProjectFolder"] = Path.GetFullPath(projectFolder);
            settings["InputFile"] = Resolve(projectFolder, settings["InputFile"]);
            settings["OutputFile"] = Resolve(projectFolder, settings["OutputFile"]);
            settings["QueueFile"] = Resolve(projectFolder, settings["QueueFile"]);
            settings["EvidenceDirectory"] = Resolve(projectFolder, settings["EvidenceDirectory"]);
            var formPath = Resolve(projectFolder, settings["LegacyFormRelativePath"]);
            settings["LegacyFormPath"] = formPath;
            settings["LegacyFormUrl"] = new Uri(formPath).AbsoluteUri;

            if (!File.Exists(settings["InputFile"]))
            {
                throw new InvalidOperationException("The input workbook was not found at '" + settings["InputFile"] + "'.");
            }

            if (!Directory.Exists(settings["EvidenceDirectory"]))
            {
                throw new InvalidOperationException("The evidence folder was not found at '" + settings["EvidenceDirectory"] + "'.");
            }

            if (usesForm && !File.Exists(formPath))
            {
                throw new InvalidOperationException("The legacy claims form was not found at '" + formPath + "'.");
            }

            if (usesApi && IsPlaceholder(settings["ApiBaseUrl"]))
            {
                throw new InvalidOperationException(
                    "ApiBaseUrl is still the placeholder '" + settings["ApiBaseUrl"].Trim() + "'. Put the pipeline base URL in Config.xlsx, or set SubmissionMode to LegacyForm to run the form on its own.");
            }

            var outputDirectory = Path.GetDirectoryName(settings["OutputFile"]);
            if (!string.IsNullOrEmpty(outputDirectory)) Directory.CreateDirectory(outputDirectory);
            var queueDirectory = Path.GetDirectoryName(settings["QueueFile"]);
            if (!string.IsNullOrEmpty(queueDirectory)) Directory.CreateDirectory(queueDirectory);
        }

        public static bool UsesForm(string? mode)
        {
            var canonical = CanonicalMode(mode);
            return canonical == "LegacyForm" || canonical == "Both";
        }

        public static bool UsesApi(string? mode)
        {
            var canonical = CanonicalMode(mode);
            return canonical == "Api" || canonical == "Both";
        }

        public static string CanonicalMode(string? mode)
        {
            var trimmed = (mode ?? "").Trim();
            if (trimmed.Equals("LegacyForm", StringComparison.OrdinalIgnoreCase)) return "LegacyForm";
            if (trimmed.Equals("Api", StringComparison.OrdinalIgnoreCase)) return "Api";
            if (trimmed.Equals("Both", StringComparison.OrdinalIgnoreCase)) return "Both";
            return trimmed;
        }

        public static int ReadInt(IDictionary<string, string> settings, string key)
        {
            return int.Parse(settings[key], CultureInfo.InvariantCulture);
        }

        public static bool IsPlaceholder(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return true;
            var trimmed = url.Trim().TrimEnd('/');
            return trimmed.Equals("https://example.invalid", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("http://example.invalid", StringComparison.OrdinalIgnoreCase);
        }

        private static void RequireInt(IDictionary<string, string> settings, string key)
        {
            if (!int.TryParse(settings[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0)
            {
                throw new InvalidOperationException("Config.xlsx value '" + key + "' must be a whole number of 0 or more.");
            }
        }

        private static string Resolve(string projectFolder, string path)
        {
            var trimmed = path.Trim();
            if (Path.IsPathRooted(trimmed)) return Path.GetFullPath(trimmed);
            var normalised = trimmed.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            return Path.GetFullPath(Path.Combine(projectFolder, normalised));
        }
    }
}
