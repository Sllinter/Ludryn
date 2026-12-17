using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Ludryn.Services;

// Shared by the window and the cached settings page, always called on the UI thread.
internal sealed class AppUpdateService(
    Version currentVersion, GitHubReleaseClient releases, string temporaryFolder,
    Func<string, Task> runInstaller)
{
    private readonly string _updateFolder = Path.Combine(temporaryFolder, "LudrynUpdates");
    public Version CurrentVersion { get; } = currentVersion;
    public AppUpdate? Available { get; private set; }
    public bool IsBusy { get; private set; }
    public string Status { get; private set; } = "Aguardando a primeira verificação.";
    public event Action? Changed;

    public async Task CheckAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        SetStatus("Buscando atualizações no GitHub…");
        try
        {
            Available = await releases.FindUpdateAsync(CurrentVersion);
            Status = Available is null
                ? "O Ludryn está atualizado."
                : $"Versão {Available.Version} disponível. O Ludryn será reiniciado após a atualização.";
        }
        catch (Exception ex)
        {
            Available = null;
            LudrynLogger.Error("update", "Falha na verificação.", ex);
            Status = ex is InvalidDataException
                ? "A versão publicada está incompleta. Tente buscar novamente mais tarde."
                : "Não foi possível consultar o GitHub. Verifique sua conexão e tente novamente.";
        }
        finally
        {
            IsBusy = false;
            Changed?.Invoke();
        }
    }

    public async Task InstallAsync()
    {
        if (IsBusy || Available is not { } update)
        {
            return;
        }

        IsBusy = true;
        var path = Path.Combine(_updateFolder, $"Ludryn-Setup-{Guid.NewGuid():N}.exe");
        try
        {
            Directory.CreateDirectory(_updateFolder);
            SetStatus("Preparando o download…");
            await releases.DownloadAsync(update, path, percent => SetStatus($"Baixando o Ludryn {update.Version}… {percent}%"));
            SetStatus("Verificando a integridade do instalador…");
            // Keep the verified file locked against replacement until the installer starts.
            await using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = await SHA256.HashDataAsync(file);
            if (!Convert.ToHexString(hash).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("SHA-256 incorreto.");
            }

            SetStatus("Confirme a solicitação do Windows para concluir a atualização.");
            await runInstaller(path);
            Status = "Instalador encerrado. Verifique a versão ao reabrir o Ludryn.";
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Status = "Atualização cancelada. Você pode tentar novamente.";
        }
        catch (Exception ex)
        {
            LudrynLogger.Error("update", "Falha na atualização.", ex);
            Status = ex switch
            {
                InvalidDataException => "O instalador não passou na verificação de integridade. Busque atualizações novamente.",
                Win32Exception or InvalidOperationException => "O Windows não concluiu a instalação. Tente novamente.",
                _ => "Não foi possível baixar a atualização. Verifique a conexão e o espaço em disco e tente novamente."
            };
        }
        finally
        {
            DeleteInstaller(path);
            IsBusy = false;
            Changed?.Invoke();
        }
    }

    public void CleanPreviousDownloads()
    {
        // MSIX closes the old app during deployment, before InstallAsync can clean up.
        try
        {
            if (Directory.Exists(_updateFolder))
            {
                foreach (var path in Directory.EnumerateFiles(_updateFolder, "Ludryn-Setup-*.exe"))
                {
                    DeleteInstaller(path);
                }
            }
        }
        catch (Exception ex)
        {
            LudrynLogger.Error("update", "Falha ao listar instaladores anteriores.", ex);
        }
    }

    private static void DeleteInstaller(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            LudrynLogger.Error("update", "Falha ao remover o instalador temporário.", ex);
        }
    }

    private void SetStatus(string status)
    {
        Status = status;
        Changed?.Invoke();
    }

    public static async Task RunInstallerAsync(string path)
    {
        using var process = await Task.Run(() => Process.Start(new ProcessStartInfo(path, "--update")
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Environment.SystemDirectory
        })) ?? throw new InvalidOperationException("Não foi possível abrir o instalador.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"O instalador retornou o código {process.ExitCode}.");
        }
    }
}
