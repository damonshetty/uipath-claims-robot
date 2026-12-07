using System.Data;
using System.IO;
using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    public class BuildResultsTable : CodedWorkflow
    {
        [Workflow]
        public DataTable Execute(string queuePath, string outputFile)
        {
            var items = IntakeQueue.ReadAll(queuePath);
            var table = ResultsTable.FromQueue(items);
            if (!string.IsNullOrWhiteSpace(outputFile))
            {
                var csvPath = Path.ChangeExtension(outputFile, ".csv");
                ResultsTable.WriteCsv(csvPath, table);
                Log("Wrote " + csvPath + ". " + ResultsTable.Summarise(items));
            }
            else
            {
                Log(ResultsTable.Summarise(items));
            }

            return table;
        }
    }
}
