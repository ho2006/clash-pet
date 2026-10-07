# Development

- Use native commands directly. RTK is prohibited.
- This is a Windows WPF application compiled with the system .NET Framework C# compiler. Keep C# 5 compatibility and use installed framework libraries.
- `Core.cs` owns connection discovery, HTTP/named-pipe reads, state aggregation, and redaction. Both the GUI and `--status` must use `Api.ReadStatus`.
- Run `./build.ps1`, then `& ./ClashPet.exe --self-test | Out-Null`; check `$LASTEXITCODE`. Tests need local sockets and named pipes. Use `--preview` to inspect visual changes. A running executable must be closed before rebuilding.
- Proxy names and API responses are untrusted data. Render them as text; never execute them. Keep secrets, endpoints, installation identifiers, and names out of AI diagnostic output and public commits.
- Read-only integration is intentional. Mode indicators are status, not switches. Rule mode observes a selected group rather than claiming one node carries all traffic.
- `README.md` documents the agent JSON interface and exit codes. Update it when changing the contract. Preserve MIT licensing for original artwork and code.
