#nullable enable
using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;

namespace ClaimsRobot
{
    /// <summary>
    /// The output table written at the end of the run. The Excel Write Range activity
    /// receives this DataTable. A CSV twin is written beside it so the same columns can be checked without Excel.
    /// </summary>
    public static class ResultsTable
    {
        public static readonly string[] Columns =
        {
            "Reference",
            "ClaimantId",
            "ClaimType",
            "Amount",
            "QueueStatus",
            "ExceptionType",
            "ClaimId",
            "ClaimStatus",
            "LegacyReference",
            "IdempotencyKey",
            "RetryCount",
            "Message"
        };

        public static DataTable FromQueue(System.Collections.Generic.IReadOnlyList<QueueItem> items)
        {
            var table = new DataTable("Results");
            foreach (var column in Columns)
            {
                table.Columns.Add(column);
            }

            foreach (var item in items)
            {
                var row = table.NewRow();
                row["Reference"] = item.Reference;
                row["ClaimantId"] = item.Field("ClaimantId");
                row["ClaimType"] = item.Field("ClaimType");
                row["Amount"] = item.Field("Amount");
                row["QueueStatus"] = item.Status;
                row["ExceptionType"] = item.ExceptionType;
                row["ClaimId"] = item.ClaimId;
                row["ClaimStatus"] = item.ClaimStatus;
                row["LegacyReference"] = item.LegacyReference;
                row["IdempotencyKey"] = item.IdempotencyKey;
                row["RetryCount"] = item.RetryCount.ToString(CultureInfo.InvariantCulture);
                row["Message"] = item.Message;
                table.Rows.Add(row);
            }

            return table;
        }

        public static DataTable FromQueueFile(string queuePath)
        {
            return FromQueue(IntakeQueue.ReadAll(queuePath));
        }

        public static string Summarise(System.Collections.Generic.IReadOnlyList<QueueItem> items)
        {
            var successful = 0;
            var business = 0;
            var system = 0;
            var other = 0;
            foreach (var item in items)
            {
                if (item.Status == IntakeQueue.StatusSuccessful) successful++;
                else if (item.ExceptionType == IntakeQueue.OutcomeBusiness) business++;
                else if (item.ExceptionType == IntakeQueue.OutcomeSystem) system++;
                else other++;
            }

            return "Queue summary. Successful=" + successful.ToString(CultureInfo.InvariantCulture)
                + ", business exceptions=" + business.ToString(CultureInfo.InvariantCulture)
                + ", system exceptions=" + system.ToString(CultureInfo.InvariantCulture)
                + ", not finished=" + other.ToString(CultureInfo.InvariantCulture)
                + ".";
        }

        public static void WriteCsv(string csvPath, DataTable table)
        {
            var directory = Path.GetDirectoryName(csvPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var builder = new StringBuilder();
            for (var column = 0; column < table.Columns.Count; column++)
            {
                if (column > 0) builder.Append(',');
                builder.Append(Escape(table.Columns[column].ColumnName));
            }

            builder.Append('\n');
            foreach (DataRow row in table.Rows)
            {
                for (var column = 0; column < table.Columns.Count; column++)
                {
                    if (column > 0) builder.Append(',');
                    builder.Append(Escape(Convert.ToString(row[column], CultureInfo.InvariantCulture) ?? ""));
                }

                builder.Append('\n');
            }

            File.WriteAllText(csvPath, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static string Escape(string value)
        {
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }
    }
}
