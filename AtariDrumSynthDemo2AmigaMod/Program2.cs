using System;
using System.Diagnostics;
using System.Globalization;
using OpenCvSharp;
using System.Collections.Generic;
using System.IO;

namespace AtariDrumSynthDemo2AmigaMod
{
    internal class Program2
    {
        // Nastavitelný časový interval mezi beaty
        private const double BeatInterval = 0.11; // Průměrný časový interval mezi beaty
        //private const double StartTimeInSeconds = 9.968; // Začátek na 9., téměř na 10. sekundě
        private const double StartTimeInSeconds = 10.059 - BeatInterval; // Začátek na 9., téměř na 10. sekundě

        // Definice oblastí RECT k monitorování
        private readonly List<RectState2> rectStates = new()
        {
            new RectState2 { Rect = new Rect(32, 032, 8, 8), Name = "HH CLOSED" },
            new RectState2 { Rect = new Rect(32, 040, 8, 8), Name = "HH ACCENT" },
            new RectState2 { Rect = new Rect(32, 048, 8, 8), Name = "SNARE" },
            new RectState2 { Rect = new Rect(32, 056, 8, 8), Name = "BASS DRUM" },
            new RectState2 { Rect = new Rect(32, 064, 8, 8), Name = "TOM 1" },
            new RectState2 { Rect = new Rect(32, 072, 8, 8), Name = "TOM 2" },
            new RectState2 { Rect = new Rect(32, 080, 8, 8), Name = "TOM 3" },
            new RectState2 { Rect = new Rect(32, 088, 8, 8), Name = "WOOD BLOCK" },
            new RectState2 { Rect = new Rect(32, 096, 8, 8), Name = "CLAPS" },
            new RectState2 { Rect = new Rect(32, 104, 8, 8), Name = "SKIP A BEAT" }
        };

        internal void Start()
        {
            ProcessVideo();
        }

        private void ProcessVideo()
        {
            // Cesta k video souboru
            string videoPath = Path.Combine("Resources", "demo-song.mp4");

            // Otevření video souboru
            using var capture = new VideoCapture(videoPath);
            if (!capture.IsOpened())
            {
                Console.WriteLine("Nepodařilo se otevřít video soubor.");
                return;
            }

            double fps = capture.Fps;

            // Nastavení začátku zpracování od určitého času
            double videoDuration = capture.Get(VideoCaptureProperties.FrameCount) / fps;

            // Zaokrouhlíme počet kroků na nejbližší celé číslo
            int totalSteps = (int)((videoDuration - StartTimeInSeconds) / BeatInterval);

            for (int step = 0; step <= totalSteps; step++)
            {
                double actualStartPos = StartTimeInSeconds + step * BeatInterval;
                double middleFramePos = actualStartPos + BeatInterval / 2.0;

                // Nastavíme pozici ve videu
                capture.Set(VideoCaptureProperties.PosMsec, middleFramePos * 1000);

                using var frame = new Mat();
                if (!capture.Read(frame) || frame.Empty())
                {
                    Console.WriteLine("Konec videa nebo chyba při čtení snímku.");
                    break;
                }

                // Zpracování snímku
                ProcessFrame(frame, rectStates, actualStartPos, videoPath);
            }
        }

        private static void ProcessFrame(Mat frame, List<RectState2> rectStates, double actualPos, string videoPath)
        {
            bool anyActiveRect = false;

            for (int i = 0; i < rectStates.Count; i++)
            {
                RectState2 rectState = rectStates[i];

                Rect rect = rectState.Rect;

                //// Ujistěte se, že RECT je uvnitř hranic snímku
                //rect = AdjustRect(rect, frame.Width, frame.Height);

                // Výřez oblasti zájmu (ROI)
                using var roi = new Mat(frame, rect);

                // Konverze ROI na odstíny šedi
                using var gray = new Mat();
                Cv2.CvtColor(roi, gray, ColorConversionCodes.BGR2GRAY);

                // Výpočet průměrné intenzity pixelů
                Scalar mean = Cv2.Mean(gray);

                // Detekce změny na základě prahové hodnoty
                bool isActive = mean.Val0 > 68; // Upravit práh podle potřeby

                // Pokud RECT je aktivní
                if (isActive)
                {
                    anyActiveRect = true;

                    // Výpis do konzole
                    Console.WriteLine($"{actualPos - 9.96:F2}s -> RECT: {i} - {rectState.Name}");

                    // Pokud jsme vzorek pro tento RECT ještě neuložili, uložíme ho
                    if (!rectState.HasSample)
                    {
                        rectState.HasSample = true;

                        // Uložení audio segmentu
                        ExtractAudioSegment(videoPath, actualPos, BeatInterval, i, rectState);
                    }
                }
            }

            // Pokud žádný RECT není aktivní, můžete zvolit, zda chcete něco vypsat nebo ne
            if (!anyActiveRect)
            {
                // Volitelně můžete vypsat, že žádný RECT není aktivní
                // Console.WriteLine($"{actualPos - 9.96:F2}s -> Žádný aktivní RECT");
            }
        }

        private static void ExtractAudioSegment(string videoPath, double startTime, double duration, int rectIndex, RectState2 rectState)
        {
            // Cesta k výstupnímu souboru
            var outputPath = $"Sample-{rectIndex:D3}-{rectState.Name}.wav";

            // Příkaz pro FFmpeg
            var arguments = $"-y -i \"{videoPath}\" -ss {startTime.ToString(CultureInfo.InvariantCulture)} -t {duration.ToString(CultureInfo.InvariantCulture)} -acodec pcm_s16le -ar 44100 -ac 2 \"{outputPath}\"";

            // Spuštění procesu FFmpeg
            var startInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = new Process { StartInfo = startInfo };
            process.Start();
            string output = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                Console.WriteLine($"Chyba při extrakci audia pro RECT {rectIndex}: {output}");
            }
            else
            {
                Console.WriteLine($"Audio segment pro RECT {rectIndex} uložen do {outputPath}");
            }
        }

        private static Rect AdjustRect(Rect rect, int frameWidth, int frameHeight)
        {
            int x = Math.Max(0, rect.X);
            int y = Math.Max(0, rect.Y);
            int width = Math.Min(rect.Width, frameWidth - x);
            int height = Math.Min(rect.Height, frameHeight - y);
            return new Rect(x, y, width, height);
        }
    }

    internal sealed class RectState2
    {
        public string Name { get; set; }
        public Rect Rect { get; set; }
        public bool HasSample { get; set; }
    }
}
