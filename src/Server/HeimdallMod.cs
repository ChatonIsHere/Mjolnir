using System;

namespace Mjolnir;

// The Heimdall mod (optional, server): reached through its console commands, so there's no reference to it.
internal static class HeimdallMod
{
    // Runs one of its commands; if that fails (no Heimdall here, or the command went wrong), says why, once a call.
    public static void Run(string command, Action<string> failed) =>
        Core.Guard("heimdall", () => Alta.Console.CommandService.Handle(command).ContinueWith(t =>
        {
            var error = t.IsFaulted ? t.Exception?.GetBaseException() : t.Result?.Exception;
            if (error != null) failed(error.Message.Split('\n')[0].Trim());
        }));

    // A player's name as one console argument.
    public static string Quote(string text) => $"\"{text.Replace('"', '\'')}\"";
}
