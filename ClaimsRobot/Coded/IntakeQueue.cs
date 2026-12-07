#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ClaimsRobot
{
    /// <summary>
    /// A local stand-in for an Orchestrator queue. Status words match the ones a performer
    /// would set on a queue item: New, In Progress, Successful, Failed.
    /// </summary>
    public static class IntakeQueue
    {
        public const string StatusNew = "New";
        public const string StatusInProgress = "In Progress";
        public const string StatusSuccessful = "Successful";
        public const string StatusFailed = "Failed";

        public const string OutcomeSuccess = "Success";
        public const string OutcomeBusiness = "Business";
        public const string OutcomeSystem = "System";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public static void CreateEmpty(string queuePath)
        {
            Save(queuePath, new List<QueueItem>());
        }

        public static void DeleteIfExists(string queuePath)
        {
            if (!string.IsNullOrWhiteSpace(queuePath) && File.Exists(queuePath))
            {
                File.Delete(queuePath);
            }
        }

        public static IReadOnlyList<QueueItem> ReadAll(string queuePath)
        {
            if (!File.Exists(queuePath)) return new List<QueueItem>();
            var document = JsonSerializer.Deserialize<QueueDocument>(File.ReadAllText(queuePath), JsonOptions);
            if (document == null || document.Items == null) return new List<QueueItem>();
            return document.Items;
        }

        public static void AppendCells(string queuePath, IReadOnlyDictionary<string, string> cells)
        {
            var items = ReadAll(queuePath).ToList();
            var reference = Cell(cells, "Reference");
            var row = new QueueItem
            {
                Reference = reference,
                Status = StatusNew,
                ExceptionType = "",
                RetryCount = 0,
                Message = "",
                ClaimId = "",
                ClaimStatus = "",
                LegacyReference = "",
                IdempotencyKey = ClaimRules.IdempotencyKeyFor(reference),
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["ClaimantId"] = Cell(cells, "ClaimantId"),
                    ["ClaimType"] = Cell(cells, "ClaimType"),
                    ["Amount"] = Cell(cells, "Amount"),
                    ["ResidencyConfirmed"] = Cell(cells, "ResidencyConfirmed"),
                    ["Flags"] = Cell(cells, "Flags"),
                    ["EvidenceFileName"] = Cell(cells, "EvidenceFileName"),
                    ["EvidenceContentType"] = Cell(cells, "EvidenceContentType"),
                    ["DisplayName"] = Cell(cells, "DisplayName")
                }
            };

            if (IsBlankRow(row)) return;

            if (reference.Length == 0)
            {
                row.Reference = "MISSING-" + (items.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                row.IdempotencyKey = ClaimRules.IdempotencyKeyFor(row.Reference);
                row.Status = StatusFailed;
                row.ExceptionType = OutcomeBusiness;
                row.Message = "Reference is required.";
                items.Add(row);
                Save(queuePath, items);
                return;
            }

            if (items.Any(item => string.Equals(item.Reference, reference, StringComparison.OrdinalIgnoreCase)))
            {
                row.Status = StatusFailed;
                row.ExceptionType = OutcomeBusiness;
                row.Message = "Duplicate reference \"" + reference + "\". The first row with this reference is the one that will be processed.";
                row.Reference = reference + "#duplicate-" + (items.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                row.IdempotencyKey = "";
                items.Add(row);
                Save(queuePath, items);
                return;
            }

            items.Add(row);
            Save(queuePath, items);
        }

        public static void RememberLegacy(string queuePath, string reference, string legacyReference, string legacyStatus)
        {
            var items = ReadAll(queuePath).ToList();
            var item = items.FirstOrDefault(candidate =>
                string.Equals(candidate.Reference, reference, StringComparison.Ordinal)
                && candidate.Status == StatusInProgress);
            if (item == null) return;
            item.LegacyReference = legacyReference ?? "";
            if (!string.IsNullOrWhiteSpace(legacyStatus))
            {
                var note = "Legacy form status: " + legacyStatus.Trim() + ".";
                item.Message = string.IsNullOrWhiteSpace(item.Message) ? note : item.Message + " " + note;
            }

            Save(queuePath, items);
        }

        public static QueueItem? TakeNext(string queuePath)
        {
            var items = ReadAll(queuePath).ToList();
            var next = items.FirstOrDefault(item => item.Status == StatusNew);
            if (next == null) return null;
            next.Status = StatusInProgress;
            next.ClaimId = "";
            next.ClaimStatus = "";
            next.LegacyReference = "";
            next.Message = "";
            Save(queuePath, items);
            return next;
        }

        /// <summary>
        /// MaxRetryNumber is the number of extra attempts after the first failure.
        /// A value of 2 means three attempts in total, which is the REFramework meaning.
        /// </summary>
        public static void Complete(string queuePath, string reference, string outcome, string message, string claimId, string claimStatus, string legacyReference, int maxRetryNumber)
        {
            var items = ReadAll(queuePath).ToList();
            var item = items.FirstOrDefault(candidate =>
                string.Equals(candidate.Reference, reference, StringComparison.Ordinal)
                && candidate.Status == StatusInProgress);
            if (item == null)
            {
                throw new InvalidOperationException(
                    "No in-progress queue item exists for reference '" + reference + "'. The local queue file may have been edited while the robot was running.");
            }

            item.Message = message ?? "";
            if (!string.IsNullOrEmpty(claimId)) item.ClaimId = claimId;
            if (!string.IsNullOrEmpty(claimStatus)) item.ClaimStatus = claimStatus;
            if (!string.IsNullOrEmpty(legacyReference)) item.LegacyReference = legacyReference;

            if (outcome == OutcomeSuccess)
            {
                item.Status = StatusSuccessful;
                item.ExceptionType = "";
            }
            else if (outcome == OutcomeBusiness)
            {
                item.Status = StatusFailed;
                item.ExceptionType = OutcomeBusiness;
            }
            else if (outcome == OutcomeSystem)
            {
                item.RetryCount += 1;
                if (item.RetryCount <= maxRetryNumber)
                {
                    item.Status = StatusNew;
                    item.ExceptionType = "";
                }
                else
                {
                    item.Status = StatusFailed;
                    item.ExceptionType = OutcomeSystem;
                }
            }
            else
            {
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Outcome must be Success, Business, or System.");
            }

            Save(queuePath, items);
        }

        private static bool IsBlankRow(QueueItem row)
        {
            if (row.Reference.Length > 0) return false;
            return row.Fields.Values.All(value => string.IsNullOrWhiteSpace(value));
        }

        private static string Cell(IReadOnlyDictionary<string, string> cells, string name)
        {
            foreach (var pair in cells)
            {
                if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    return (pair.Value ?? "").Trim();
                }
            }

            return "";
        }

        private static void Save(string queuePath, List<QueueItem> items)
        {
            var directory = Path.GetDirectoryName(queuePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var document = new QueueDocument { Version = 1, Items = items };
            var json = JsonSerializer.Serialize(document, JsonOptions);
            var temporary = queuePath + ".tmp";
            File.WriteAllText(temporary, json);
            if (File.Exists(queuePath)) File.Delete(queuePath);
            File.Move(temporary, queuePath);
        }

        private sealed class QueueDocument
        {
            public int Version { get; set; }
            public List<QueueItem> Items { get; set; } = new List<QueueItem>();
        }
    }

    public sealed class QueueItem
    {
        public string Reference { get; set; } = "";
        public string Status { get; set; } = IntakeQueue.StatusNew;
        public string ExceptionType { get; set; } = "";
        public int RetryCount { get; set; }
        public string Message { get; set; } = "";
        public string ClaimId { get; set; } = "";
        public string ClaimStatus { get; set; } = "";
        public string LegacyReference { get; set; } = "";
        public string IdempotencyKey { get; set; } = "";
        public Dictionary<string, string> Fields { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Field(string name)
        {
            foreach (var pair in Fields)
            {
                if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    return pair.Value ?? "";
                }
            }

            return "";
        }
    }
}
