using Sandbox.ModAPI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace SEMCPBridge
{
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public sealed class SEMCPBridgeSession : MySessionComponentBase
    {
        const string CommandFile = "se_mcp_command.txt";
        const string ResultFile = "se_mcp_result.json";
        const string TelemetryFile = "se_mcp_telemetry.json";

        int _tick;
        string _lastCommandId = "";

        public override void LoadData()
        {
            WriteResult("boot", true, "SE-MCP Bridge loaded.");
        }

        protected override void UnloadData()
        {
            WriteResult("shutdown", true, "SE-MCP Bridge unloaded.");
        }

        public override void UpdateBeforeSimulation()
        {
            if (MyAPIGateway.Session == null) return;

            _tick++;
            if (_tick % 60 != 0) return; // about once per second

            try
            {
                WriteTelemetry();
                ProcessCommand();
            }
            catch (Exception ex)
            {
                WriteResult("exception", false, ex.ToString());
            }
        }

        void ProcessCommand()
        {
            if (!MyAPIGateway.Utilities.FileExistsInGlobalStorage(CommandFile))
                return;

            string raw;
            using (TextReader r = MyAPIGateway.Utilities.ReadFileInGlobalStorage(CommandFile))
                raw = r.ReadToEnd();

            Dictionary<string, string> cmd = ParseKv(raw);
            string id = Get(cmd, "id");
            string verb = Get(cmd, "verb");
            string arg = Get(cmd, "arg");

            if (string.IsNullOrWhiteSpace(id) || id == _lastCommandId)
                return;

            _lastCommandId = id;

            try
            {
                MyAPIGateway.Utilities.DeleteFileInGlobalStorage(CommandFile);
            }
            catch { }

            if (verb == "ping")
            {
                WriteResult(id, true, "pong");
                return;
            }

            if (verb == "show")
            {
                MyAPIGateway.Utilities.ShowMessage("SE-MCP", arg);
                WriteResult(id, true, "message shown");
                return;
            }

            if (verb == "stop_ai_grids")
            {
                int stopped = StopTaggedGrids();
                WriteResult(id, true, "stop applied to " + stopped + " tagged grid(s)");
                return;
            }

            WriteResult(id, false, "unknown verb: " + verb);
        }

        int StopTaggedGrids()
        {
            var grids = GetTaggedGrids();
            int stopped = 0;

            foreach (IMyCubeGrid grid in grids)
            {
                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks, b => b.FatBlock != null);

                foreach (IMySlimBlock slim in blocks)
                {
                    var fat = slim.FatBlock;
                    if (fat == null) continue;

                    var gyro = fat as Sandbox.ModAPI.Ingame.IMyGyro;
                    if (gyro != null)
                        gyro.GyroOverride = false;

                    var thrust = fat as Sandbox.ModAPI.Ingame.IMyThrust;
                    if (thrust != null)
                        thrust.ThrustOverridePercentage = 0f;

                    var controller = fat as Sandbox.ModAPI.Ingame.IMyShipController;
                    if (controller != null)
                        controller.DampenersOverride = true;
                }

                stopped++;
            }

            return stopped;
        }

        HashSet<IMyCubeGrid> GetTaggedGrids()
        {
            var tagged = new HashSet<IMyCubeGrid>();
            var entities = new HashSet<IMyEntity>();

            MyAPIGateway.Entities.GetEntities(entities, e => e is IMyCubeGrid);

            foreach (IMyEntity ent in entities)
            {
                var grid = ent as IMyCubeGrid;
                if (grid == null || grid.MarkedForClose) continue;

                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks, b => b.FatBlock != null);

                foreach (IMySlimBlock slim in blocks)
                {
                    var terminal = slim.FatBlock as Sandbox.ModAPI.Ingame.IMyTerminalBlock;
                    if (terminal == null) continue;

                    if (terminal.CustomName != null && terminal.CustomName.Contains("[AI]"))
                    {
                        tagged.Add(grid);
                        break;
                    }
                }
            }

            return tagged;
        }

        void WriteTelemetry()
        {
            var grids = GetTaggedGrids();
            var sb = new StringBuilder();

            sb.Append("{");
            sb.Append("\"ok\":true,");
            sb.Append("\"session\":\"").Append(Escape(MyAPIGateway.Session.Name)).Append("\",");
            sb.Append("\"tag\":\"[AI]\",");
            sb.Append("\"grids\":[");

            bool first = true;

            foreach (IMyCubeGrid grid in grids)
            {
                if (!first) sb.Append(",");
                first = false;

                var pos = grid.GetPosition();
                double speed = grid.Physics != null ? grid.Physics.LinearVelocity.Length() : 0.0;

                int blockCount = 0;
                var blocks = new List<IMySlimBlock>();
                grid.GetBlocks(blocks);
                blockCount = blocks.Count;

                sb.Append("{");
                sb.Append("\"id\":").Append(grid.EntityId).Append(",");
                sb.Append("\"name\":\"").Append(Escape(grid.DisplayName)).Append("\",");
                sb.Append("\"blocks\":").Append(blockCount).Append(",");
                sb.Append("\"speed\":").Append(speed.ToString("0.00", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"x\":").Append(pos.X.ToString("0.00", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"y\":").Append(pos.Y.ToString("0.00", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"z\":").Append(pos.Z.ToString("0.00", CultureInfo.InvariantCulture));
                sb.Append("}");
            }

            sb.Append("]}");

            WriteGlobal(TelemetryFile, sb.ToString());
        }

        void WriteResult(string id, bool ok, string message)
        {
            string json =
                "{" +
                "\"id\":\"" + Escape(id) + "\"," +
                "\"ok\":" + (ok ? "true" : "false") + "," +
                "\"message\":\"" + Escape(message) + "\"" +
                "}";

            WriteGlobal(ResultFile, json);
        }

        void WriteGlobal(string file, string text)
        {
            using (TextWriter w = MyAPIGateway.Utilities.WriteFileInGlobalStorage(file))
                w.Write(text);
        }

        Dictionary<string, string> ParseKv(string raw)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var lines = raw.Replace("\r", "").Split('\n');

            foreach (string line in lines)
            {
                int idx = line.IndexOf('=');
                if (idx <= 0) continue;

                string k = line.Substring(0, idx).Trim();
                string v = line.Substring(idx + 1).Trim();
                d[k] = v;
            }

            return d;
        }

        string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }

        string Escape(string s)
        {
            if (s == null) return "";

            return s
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\n", "\\n")
                .Replace("\r", "");
        }
    }
}
