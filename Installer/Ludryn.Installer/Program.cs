using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;

namespace Ludryn.Installer;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new InstallerForm(args is ["--update"]));
    }
}

internal sealed class InstallerForm : Form
{
    private const string FseToolUrl =
        "https://github.com/8bit2qubit/XboxFullScreenExperienceTool";

    private readonly Label _title = new()
    {
        AutoSize = false,
        Font = new Font("Segoe UI", 20, FontStyle.Bold),
        ForeColor = Color.White,
        Text = "Instalando Ludryn",
        TextAlign = ContentAlignment.MiddleLeft
    };

    private readonly Label _status = new()
    {
        AutoSize = false,
        Font = new Font("Segoe UI", 10),
        ForeColor = Color.FromArgb(205, 205, 215),
        Text = "Preparando o Xbox Home App...",
        TextAlign = ContentAlignment.MiddleLeft
    };

    private readonly ProgressBar _progress = new()
    {
        Style = ProgressBarStyle.Marquee,
        MarqueeAnimationSpeed = 24
    };

    public InstallerForm(bool update)
    {
        Text = "Ludryn Setup";
        BackColor = Color.FromArgb(13, 13, 17);
        ClientSize = new Size(560, 220);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        _title.SetBounds(34, 30, 490, 50);
        _status.SetBounds(36, 91, 488, 54);
        _progress.SetBounds(36, 158, 488, 18);
        Controls.AddRange([_title, _status, _progress]);

        Shown += async (_, _) =>
        {
            if (update)
            {
                _title.Text = "Atualizando Ludryn";
                await InstallAsync(update: true);
                return;
            }

            var prerequisitesConfirmed = MessageBox.Show(
                this,
                "Antes de instalar o Ludryn:\n\n" +
                "1. Atualize o Windows 11.\n" +
                "2. Execute o Xbox Full Screen Experience Tool para habilitar o FSE/Handheld Mode.\n" +
                "3. O instalador vai habilitar o Modo de Desenvolvedor do Windows, necessario para registrar o Xbox Home App.\n" +
                "4. Depois, selecione o Ludryn como Xbox Home App.\n\n" +
                "O FSE ja esta habilitado neste computador?",
                "Pre-requisitos do Ludryn",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (prerequisitesConfirmed != DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo(FseToolUrl)
                {
                    UseShellExecute = true
                });
                Close();
                return;
            }

            await InstallAsync(update: false);
        };
        FormClosing += (_, e) =>
        {
            if (_progress.Style == ProgressBarStyle.Marquee)
            {
                e.Cancel = true;
            }
        };
    }

    private async Task InstallAsync(bool update)
    {
        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            $"LudrynSetup-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(temporaryDirectory);

            SetStatus("Extraindo os componentes do Ludryn...");
            var certificatePath = ExtractResource(
                "Ludryn.Payload.Ludryn.cer",
                Path.Combine(temporaryDirectory, "Ludryn.cer"));
            var runtimePath = ExtractResource(
                "Ludryn.Payload.WindowsAppRuntime.msix",
                Path.Combine(temporaryDirectory, "WindowsAppRuntime.msix"));
            var packagePath = ExtractResource(
                "Ludryn.Payload.Ludryn.msix",
                Path.Combine(temporaryDirectory, "Ludryn.msix"));

            SetStatus("Registrando a assinatura segura do aplicativo...");
            await Task.Run(() => TrustCertificate(certificatePath, update));

            if (!update)
            {
                await EnableDeveloperModeAsync();
            }

            SetStatus("Preparando os componentes do Windows...");
            var runtimeCommand = $$"""
                $requiredVersion = [version]'2.1.3.0';
                $installedRuntime = Get-AppxPackage -Name 'Microsoft.WindowsAppRuntime.2' |
                    Where-Object { $_.Architecture -eq 'X64' } |
                    Sort-Object { [version]$_.Version } -Descending |
                    Select-Object -First 1;
                if (-not $installedRuntime -or [version]$installedRuntime.Version -lt $requiredVersion) {
                    Add-AppxPackage -Path {{Quote(runtimePath)}} -ForceUpdateFromAnyVersion
                }
                """;
            await RunPowerShellAsync(runtimeCommand);

            if (update)
            {
                SetStatus("Aplicando a atualização do Ludryn...");
                await UpdatePackageAsync(packagePath);
                CloseAfterUpdate();
                return;
            }

            SetStatus("Instalando o Ludryn como Xbox Home App...");
            var dataBackupPath = Path.Combine(temporaryDirectory, "UserDataBackup");
            var installCommand = $$"""
                $backupRoot = {{Quote(dataBackupPath)}};
                $externalData = Join-Path $env:LOCALAPPDATA 'Ludryn';
                $packageLocalState = Join-Path $env:LOCALAPPDATA 'Packages\Kauac.Ludryn_d9yz5w7yexjqp\LocalState';

                function Copy-LudrynDirectory($source, $destination) {
                    if (-not (Test-Path -LiteralPath $source)) {
                        return;
                    }

                    New-Item -ItemType Directory -Force -Path $destination | Out-Null;
                    Get-ChildItem -LiteralPath $source -Force -ErrorAction SilentlyContinue |
                        ForEach-Object {
                            Copy-Item -LiteralPath $_.FullName -Destination $destination -Recurse -Force -ErrorAction Stop;
                        };
                }

                function Backup-LudrynData {
                    New-Item -ItemType Directory -Force -Path $backupRoot | Out-Null;
                    Copy-LudrynDirectory $externalData (Join-Path $backupRoot 'ExternalData');
                    Copy-LudrynDirectory $packageLocalState (Join-Path $backupRoot 'PackageLocalState');
                }

                function Restore-LudrynData {
                    Copy-LudrynDirectory (Join-Path $backupRoot 'ExternalData') $externalData;
                    Copy-LudrynDirectory (Join-Path $backupRoot 'PackageLocalState') $packageLocalState;
                }

                Backup-LudrynData;
                Get-Process -Name 'Ludryn' -ErrorAction SilentlyContinue |
                    Stop-Process -Force -ErrorAction SilentlyContinue;

                try {
                    Add-AppxPackage -Path {{Quote(packagePath)}} -ForceApplicationShutdown -ForceUpdateFromAnyVersion -ErrorAction Stop;
                }
                catch {
                    $installError = $_;
                    $existing = Get-AppxPackage -Name 'Kauac.Ludryn';
                    if (-not $existing) {
                        throw $installError;
                    }

                    try {
                        Remove-AppxPackage -Package $existing.PackageFullName -PreserveApplicationData -ErrorAction Stop;
                    }
                    catch {
                        $remaining = Get-AppxPackage -Name 'Kauac.Ludryn';
                        if ($remaining) {
                            Remove-AppxPackage -Package $remaining.PackageFullName -ErrorAction Stop;
                        }
                    }

                    Restore-LudrynData;
                    Add-AppxPackage -Path {{Quote(packagePath)}} -ForceApplicationShutdown -ForceUpdateFromAnyVersion -ErrorAction Stop;
                }

                Restore-LudrynData;
                if (-not (Get-AppxPackage -Name 'Kauac.Ludryn')) {
                    throw 'O Windows nao confirmou a instalacao do Ludryn.'
                }
                """;
            await RunPowerShellAsync(installCommand);

            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Value = 100;
            _title.Text = "Ludryn instalado";
            _status.Text = "Agora selecione o Ludryn em Configuracoes > Jogos > Experiencia de tela inteira.";

            var openSettings = MessageBox.Show(
                this,
                "O Ludryn foi instalado como Xbox Home App.\n\nDeseja abrir as Configuracoes do Windows agora?",
                "Instalacao concluida",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (openSettings == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo("ms-settings:gaming")
                {
                    UseShellExecute = true
                });
            }

            Close();
        }
        catch (Exception ex)
        {
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Value = 0;
            Environment.ExitCode = 1;
            _title.Text = update ? "Não foi possível atualizar" : "Não foi possível instalar";
            _status.Text = ex.Message;
            MessageBox.Show(
                this,
                ex.ToString(),
                "Falha na instalacao do Ludryn",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            try
            {
                Directory.Delete(temporaryDirectory, true);
            }
            catch
            {
                // The temporary directory is cleaned by Windows if a file is still in use.
            }
        }
    }

    private async Task EnableDeveloperModeAsync()
    {
        SetStatus("Habilitando o Modo de Desenvolvedor do Windows...");
        var developerModeCommand = """
            $unlockPath = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock';
            New-Item -Path $unlockPath -Force | Out-Null;
            New-ItemProperty -Path $unlockPath -Name 'AllowDevelopmentWithoutDevLicense' -PropertyType DWord -Value 1 -Force | Out-Null;
            New-ItemProperty -Path $unlockPath -Name 'AllowAllTrustedApps' -PropertyType DWord -Value 1 -Force | Out-Null;
            """;
        await RunPowerShellAsync(developerModeCommand);
    }

    private static Task UpdatePackageAsync(string packagePath)
    {
        // Only perform an in-place upgrade. Never uninstall or downgrade on failure.
        return RunPowerShellAsync($$"""
            $existing = Get-AppxPackage -Name 'Kauac.Ludryn' |
                Where-Object { $_.PackageFamilyName -eq 'Kauac.Ludryn_d9yz5w7yexjqp' };
            if (-not $existing) {
                throw 'O Ludryn nao esta instalado nesta conta do Windows.';
            }

            Add-AppxPackage -Path {{Quote(packagePath)}} -ForceApplicationShutdown -ErrorAction Stop;
            $installed = Get-AppxPackage -Name 'Kauac.Ludryn' |
                Where-Object { $_.PackageFamilyName -eq $existing.PackageFamilyName };
            if (-not $installed -or [version]$installed.Version -le [version]$existing.Version) {
                throw 'O Windows nao confirmou a atualizacao do Ludryn.';
            }
            """);
    }

    private void CloseAfterUpdate()
    {
        _progress.Style = ProgressBarStyle.Continuous;
        _progress.Value = 100;
        _title.Text = "Ludryn atualizado";
        try
        {
            Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                @"shell:AppsFolder\Kauac.Ludryn_d9yz5w7yexjqp!App")
            {
                UseShellExecute = true
            });
        }
        catch (Exception)
        {
            MessageBox.Show(this, "Atualização concluída. Abra o Ludryn pelo menu Iniciar.", "Ludryn");
        }

        Close();
    }

    private void SetStatus(string status)
    {
        _status.Text = status;
        _status.Refresh();
    }

    private static string ExtractResource(string resourceName, string destination)
    {
        using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Componente ausente: {resourceName}");
        using var target = File.Create(destination);
        source.CopyTo(target);
        return destination;
    }

    private static void TrustCertificate(string certificatePath, bool update)
    {
        using var certificate = new X509Certificate2(certificatePath);
        AddCertificateToStore(certificate, StoreName.TrustedPeople);
        if (!update)
        {
            AddCertificateToStore(certificate, StoreName.Root);
        }
    }

    private static void AddCertificateToStore(X509Certificate2 certificate, StoreName storeName)
    {
        using var store = new X509Store(storeName, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        var existing = store.Certificates.Find(
            X509FindType.FindByThumbprint,
            certificate.Thumbprint,
            validOnly: false);

        if (existing.Count == 0)
        {
            store.Add(certificate);
        }
    }

    private static async Task RunPowerShellAsync(string command)
    {
        var encodedCommand = Convert.ToBase64String(
            System.Text.Encoding.Unicode.GetBytes(
                "$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';" + command));

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = $"-NoProfile -NonInteractive -OutputFormat Text -EncodedCommand {encodedCommand}",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };

        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var error = await errorTask;

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(GetReadablePowerShellError(error, output));
        }
    }

    private static string GetReadablePowerShellError(string error, string output)
    {
        var message = string.IsNullOrWhiteSpace(error) ? output : error;
        var knownError = GetKnownInstallError(message);
        if (knownError is not null)
        {
            return knownError;
        }

        if (!message.Contains("#< CLIXML", StringComparison.OrdinalIgnoreCase))
        {
            return message.Trim();
        }

        try
        {
            var xmlStart = message.IndexOf("<Objs", StringComparison.OrdinalIgnoreCase);
            if (xmlStart < 0)
            {
                return "O Windows recusou a instalacao. Consulte os logs do instalador.";
            }

            var document = System.Xml.Linq.XDocument.Parse(message[xmlStart..]);
            var lines = document
                .Descendants()
                .Where(element => element.Name.LocalName is "S" or "ToString")
                .Select(element => System.Net.WebUtility.HtmlDecode(element.Value))
                .Select(value => value
                    .Replace("_x000D_", string.Empty, StringComparison.OrdinalIgnoreCase)
                    .Replace("_x000A_", Environment.NewLine, StringComparison.OrdinalIgnoreCase))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct()
                .ToList();

            var readableMessage = lines.Count > 0
                ? string.Join(Environment.NewLine, lines).Trim()
                : "O Windows recusou a instalacao. Consulte os logs do instalador.";
            return GetKnownInstallError(readableMessage) ?? readableMessage;
        }
        catch
        {
            return "O Windows recusou a instalacao. Consulte os logs do instalador.";
        }
    }

    private static string? GetKnownInstallError(string message)
    {
        if (message.Contains("0x800701C8", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("SCCD has an invalid catalog", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("SCCD da funcionalidade personalizada tem um catalogo invalido", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("SCCD da funcionalidade personalizada tem um catálogo inválido", StringComparison.OrdinalIgnoreCase))
        {
            return "O Windows recusou registrar a permissao de Xbox Home App do Ludryn. " +
                "Essa permissao usa um SCCD de desenvolvimento e exige que o Modo de Desenvolvedor do Windows esteja ativo. " +
                "O instalador tentou habilitar isso automaticamente; reinicie o dispositivo, confirme em Configuracoes > Privacidade e seguranca > Para desenvolvedores se o Modo de Desenvolvedor esta ativo e execute o instalador novamente. " +
                "Se o erro continuar neste dispositivo, a versao do Windows pode exigir um SCCD assinado oficialmente pela Microsoft para essa capability.";
        }

        return null;
    }

    private static string Quote(string path) =>
        $"'{path.Replace("'", "''")}'";
}
