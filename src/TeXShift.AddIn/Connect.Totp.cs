using System;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Office.Core;
using TeXShift.AddIn.Localization;
using TeXShift.Core.Logging;
using TeXShift.Core.OneNote;
using TeXShift.Core.Services;

namespace TeXShift.AddIn
{
    public partial class Connect
    {
        public async void OnGenerateTotpButtonClick(IRibbonControl control)
        {
            if (TryShowInitializationError())
            {
                return;
            }

            try
            {
                var reader = _serviceContainer.CreateContentReader(_oneNoteApp);
                var result = await reader.ExtractContentAsync();
                if (!result.IsSuccess)
                {
                    ShowTopMostMessageBox(
                        result.ErrorMessage,
                        UIResources.GetString("Totp_Title"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                if (result.Mode != DetectionMode.Selection)
                {
                    ShowTopMostMessageBox(
                        UIResources.GetString("Totp_NoSelection"),
                        UIResources.GetString("Totp_Title"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                string code;
                int remainingSeconds;
                try
                {
                    code = TotpGenerator.Generate(result.ExtractedText, DateTimeOffset.UtcNow, out remainingSeconds);
                }
                catch (FormatException ex)
                {
                    ShowTopMostMessageBox(
                        string.Format(UIResources.GetString("Totp_InvalidInput"), ex.Message),
                        UIResources.GetString("Totp_Title"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                SetClipboardText(code);
                ShowTopMostMessageBox(
                    string.Format(UIResources.GetString("Totp_Result"), code, remainingSeconds),
                    UIResources.GetString("Totp_Title"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                RuntimeLog.Write($"TOTP generation failed: {ex}");
                ShowTopMostMessageBox(
                    string.Format(UIResources.GetString("Totp_GenerationFailed"), ex.Message),
                    UIResources.GetString("Totp_Title"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static void SetClipboardText(string text)
        {
            Exception clipboardError = null;
            var clipboardThread = new Thread(() =>
            {
                try
                {
                    Clipboard.SetText(text, TextDataFormat.UnicodeText);
                }
                catch (Exception ex)
                {
                    clipboardError = ex;
                }
            });

            clipboardThread.SetApartmentState(ApartmentState.STA);
            clipboardThread.Start();
            clipboardThread.Join();

            if (clipboardError != null)
            {
                throw new InvalidOperationException("Could not copy the verification code to the clipboard.", clipboardError);
            }
        }
    }
}
