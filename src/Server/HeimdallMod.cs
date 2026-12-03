using System;

namespace Runeforged;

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

    // Runs one and hands its answer to `answer` (on a worker thread: keep to plain data there).
    public static void Ask(string command, Action<string> answer, Action<string> failed) =>
        Core.Guard("heimdall", () => Alta.Console.CommandService.Handle(command).ContinueWith(t =>
        {
            var error = t.IsFaulted ? t.Exception?.GetBaseException() : t.Result?.Exception;
            if (error != null) failed(error.Message.Split('\n')[0].Trim());
            else answer(t.Result?.ResultString ?? "");
        }));

    // A player's name as one console argument.
    public static string Quote(string text) => $"\"{text.Replace('"', '\'')}\"";
}
