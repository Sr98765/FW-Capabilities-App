using System;
using System.IO.Ports;
using System.Text;
using TechnologySolutions.Rfid.AsciiProtocol;
using TechnologySolutions.Rfid.AsciiProtocol.Commands;
using TechnologySolutions.Rfid.AsciiProtocol.Extensions;

class Program
{
    public static async Task Main()
    {
        Console.WriteLine("===============================");
        Console.WriteLine("   Firmware Capabilities App ");
        Console.WriteLine("===============================\n");

        //Gives List of all serial ports 
        var comPorts = SerialPort.GetPortNames();
        if (comPorts.Length == 0)
        {
            Console.WriteLine("No COM ports found.");
            return;
        }

        Console.WriteLine("List of available COM Ports:\n");
        for (int i = 0; i < comPorts.Length; i++)
        {
            Console.WriteLine($"{i + 1}: {comPorts[i]}");
        }

        //Ask user to select COM Port
        Console.Write("\nEnter COM port number to connect: ");
        string? input;
        int choice;

        while (true)
        {
            input = Console.ReadLine()?.Trim().ToLower(); //Read user input

            if (input == "x") //Exit if user types 'x'
            {
                Console.WriteLine("Exiting...");
                return;
            }

            if (int.TryParse(input, out choice) && choice >= 1 && choice <= comPorts.Length)
            {
                break;
            }

            Console.WriteLine("Invalid selection. Enter valid number or 'x' to exit:");
        }

        string selectedPort = comPorts[choice - 1];


        try
        {
            //Creates Reader Connection manager from SDK to find and connect to reader
            using var connectionManager = new ReaderConnectionManager();

            //Get SDK's list of readers connected through USB
            var readers = (await connectionManager.ListAvailableReadersAsync()).ToList();

            //Find or Match reader that uses selected COM port
            var reader = readers.FirstOrDefault(reader => reader.DisplayName.Contains(selectedPort));

            if (reader == null)
            {
                Console.WriteLine("Selected port is not connected to any reader.");
                return;
            }
            await connectionManager.ConnectAsync(reader); //Connects to reader

            //Creates commander that communicates with TSL reader
            using var commander = new AsciiCommander
            {
                Transport = connectionManager.ConnectionTransport
            };
            commander.AddSynchronousResponder(); //SynchronousResponder to get results from reader

            //Reads Version Info
            var version = new VersionInformationCommand();
            commander.ExecuteCommand(version, version.Responder);

            if (!version.Response.IsSuccessful)
            {
                Console.WriteLine("Failed to get version info.");
                return;
            }

            //Save serial number and Firmware version of selected reader
            string serialNum = version.SerialNumber ?? "Unknown";
            string fw = version.FirmwareVersion ?? "Unknown";

            Console.WriteLine($"\nConnected to:");
            Console.WriteLine($"{selectedPort}: {serialNum} (FW: {fw})\n"); //Shows user which reader is connected 

            //Ask user to start testing of all TSL Ascii commands
            Console.Write("\nStart Automated Test of all TSL ASCII PROTOCOL Commands? (y/n): ");
            if (Console.ReadLine()?.Trim().ToLower() != "y")
            {
                Console.WriteLine("Automated Test of Commands cancelled.");
                return;
            }

            //Creates Folder to save outputs of commands and folder name based on serial number and FW
            string basePath = @"C:\Users\sunthi\Sunil_ConsoleApp Results";  // Change this path as needed
            string folderPath = Path.Combine(basePath, $"{serialNum} (FW{fw})");
            Directory.CreateDirectory(folderPath);

            //List of all commands for testing
            string[] commands =
            {
                ".ab",".al",".ar",".bc",".bl",".bp",".bt",".da",".dp",".ea",
                ".ec",".fd",".ft",".hc",".hd",".hs",".iv",".ki",".lk",".lo",
                ".mt",".pd",".ps",".ra",".rd",".rl",".sa",".sh",".sl",".sp",
                ".sr",".ss",".st",".tm",".ts",".vr",".wa",".wr",".ws"
            };

            var summary = new List<object>();
            Console.WriteLine("\nStarting to test all commands (-n -p)\n");

            //Loop through each command and send it to reader
            for (int i = 0; i < commands.Length; i++)
            {
                string cmdText = commands[i];
                Console.WriteLine($"\n[{i + 1}/{commands.Length}]\nCommand = {cmdText}");

                //Sending command with "-n -p" using custom class
                var cmd = new AsciiCommandRunner($"{cmdText} -n -p");

                //Send the command to reader
                commander.ExecuteCommand(cmd, cmd);

                //Wait for the reader to finish responding
                await WaitForResponse(cmd);

                string response = cmd.LastResponse; //saves response that reader returned
                bool supported = !response.Contains("ER:");   //If response contains ER: the command is not supported

                Console.WriteLine($"Result: {(supported ? "Supported" : "Not Supported")}");
                Console.WriteLine(response);

                //Save each command's output in a text file
                string fileName = Path.Combine(folderPath, $"{cmdText.Trim('.').ToLower()}.txt");
                File.WriteAllText(fileName, $"[{DateTime.Now:dd-MM-yyyy HH:mm:ss}]\n{response}\n");

                //Add to summary list
                summary.Add(new
                {
                    Command = cmdText,
                    Supported = supported,
                    Parameters = ExtractPrParameters(response)
                });
            }

            //Save Parameter_summary.txt file which shows commands supported and paramertes for each command
            string summaryFile = Path.Combine(folderPath, $"Parameter_summary of {serialNum} (FW{fw}).txt");
            using (var writer = new StreamWriter(summaryFile))
            {
                foreach (var item in summary)
                {
                    writer.WriteLine($"Command: {item.GetType().GetProperty("Command")?.GetValue(item)}");
                    writer.WriteLine($"Supported: {item.GetType().GetProperty("Supported")?.GetValue(item)}");

                    var parameters = item.GetType().GetProperty("Parameters")?.GetValue(item) as List<string>;
                    writer.WriteLine("Parameters: " + (parameters != null && parameters.Any() ? string.Join(", ", parameters) : "None"));
                    writer.WriteLine(new string('=', 40));
                }
            }

            Console.WriteLine($"\nTesting completed. \nResults saved in: [{folderPath}]");

            //Disconnects from reader 
            connectionManager.Disconnect();
            Console.WriteLine("\nDisconnected. Exiting.");
        }
        catch (Exception ex) //If anything goes wrong, shows error
        {
            Console.WriteLine("Error:" + ex.Message);
            Console.WriteLine("Press Enter to exit.");
            Console.ReadLine();
        }
    }




    //------------------
    //HELPERS Function
    //------------------

    private static async Task WaitForResponse(AsciiCommandRunner cmd)
    {
        int timeout = 8000;
        int elapsed = 0;

        while (!cmd.IsResponseFinished && elapsed < timeout)
        {
            await Task.Delay(10);
            elapsed += 10;
        }
    }

    //For Extracting lines starting with "PR:" (Parameter lines)
    private static List<string> ExtractPrParameters(string response) =>
        response.Split('\n')
        .Where(l => l.StartsWith("PR:", StringComparison.OrdinalIgnoreCase))
        .Select(l => l.Trim())
        .ToList();
}




//------------------------------------------------------------
//Custom class that sends any Ascii commands to reader
//------------------------------------------------------------
public class AsciiCommandRunner : IAsciiCommand, IAsciiCommandSynchronousResponder
{
    private readonly StringBuilder buffer = new(); //Stores all response lines from reader
    private readonly string commandLine;
    private bool finished;

    public string LastResponse => buffer.ToString();
    public bool IsResponseFinished => finished;
    public string CommandName { get; }

    //Max wait time for synchronous mode
    public TimeSpan MaxSynchronousWait { get; set; } = TimeSpan.FromSeconds(5);

    public AsciiCommandRunner(string line)
    {
        commandLine = line;
        CommandName = line.Split(' ')[0]; //Extract only command name (.vr)
    }

    //What the SDK sends over the serial connection
    public string CommandLine() => commandLine + "\r\n";

    //Clear previous response data when running a new command
    public void ClearLastResponse()
    {
        buffer.Clear();
        finished = false;
    }

    public bool ProcessReceivedLine(IAsciiResponseLine line, bool moreLinesAvailable)  //Receive response line by line
    {
        buffer.AppendLine(line.FullLine);

        if (line.FullLine.StartsWith("OK:") ||   //If the reader says OK: or ER:, the response is finished
            line.FullLine.StartsWith("ER:"))
            finished = true;

        return true;
    }
}

