using System.Text;

Console.OutputEncoding = Encoding.UTF8;
return await new DevPlan.Agent.AgentApplication(Console.Out, Console.Error).RunAsync(args);
