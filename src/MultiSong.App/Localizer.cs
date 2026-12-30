using System.Globalization;
using System.Windows;

namespace MultiSong.App;

internal static class Localizer
{
    internal sealed record LanguageOption(string Code, string Name, string Culture);

    internal static IReadOnlyList<LanguageOption> Languages { get; } =
    [
        new("en", "English", "en-US"),
        new("pt", "Português", "pt-BR"),
        new("es", "Español", "es-ES"),
        new("fr", "Français", "fr-FR")
    ];

    private static readonly Dictionary<string, string[]> Entries = new()
    {
        ["AppSubtitle"] = ["Windows audio routing", "Roteamento de áudio do Windows", "Enrutamiento de audio de Windows", "Routage audio Windows"],
        ["Language"] = ["Language", "Idioma", "Idioma", "Langue"],
        ["Source"] = ["Audio source", "Fonte de áudio", "Fuente de audio", "Source audio"],
        ["CaptureDevice"] = ["Capture device", "Dispositivo de captura", "Dispositivo de captura", "Périphérique de capture"],
        ["SourceHelp"] = ["In Windows Volume Mixer, send Chrome or another app to the capture device selected here. A virtual or unused silent output keeps the original audio from playing twice.", "No Mixer de Volume do Windows, envie o áudio do Chrome ou de outro app ao dispositivo escolhido aqui. Uma saída virtual ou silenciosa evita que o som toque duas vezes.", "En el mezclador de volumen de Windows, envía Chrome u otra aplicación al dispositivo seleccionado aquí. Una salida virtual o silenciosa evita reproducir el sonido dos veces.", "Dans le mélangeur de volume de Windows, envoyez Chrome ou une autre application vers le périphérique choisi ici. Une sortie virtuelle ou silencieuse évite la double lecture."],
        ["OpenMixer"] = ["Open Windows mixer", "Abrir mixer do Windows", "Abrir mezclador de Windows", "Ouvrir le mélangeur Windows"],
        ["Master"] = ["Master", "Geral", "General", "Général"],
        ["MasterVolume"] = ["Master volume", "Volume geral", "Volumen general", "Volume général"],
        ["Synchronization"] = ["Synchronization", "Sincronização", "Sincronización", "Synchronisation"],
        ["AutoSyncHelp"] = ["Playback starts with saved or estimated delays.", "A reprodução começa com atrasos salvos ou estimados.", "La reproducción empieza con retrasos guardados o estimados.", "La lecture démarre avec des délais enregistrés ou estimés."],
        ["CorrectDrift"] = ["Continuous clock correction", "Correção contínua de desvio", "Corrección continua de deriva", "Correction continue de la dérive"],
        ["CorrectDriftHelp"] = ["Compensates for small clock differences during playback. Toggle it while listening to compare. Speaker delays stay in place.", "Compensa pequenas diferenças de relógio durante a reprodução. Ative ou desative enquanto ouve para comparar. Os atrasos das caixas são mantidos.", "Compensa pequeñas diferencias de reloj durante la reproducción. Actívala o desactívala mientras escuchas para comparar. Se mantienen los retrasos de los altavoces.", "Compense les petits écarts d’horloge pendant la lecture. Activez-la ou désactivez-la en écoutant pour comparer. Les délais des enceintes sont conservés."],
        ["Microphone"] = ["Calibration microphone", "Microfone para calibração", "Micrófono de calibración", "Microphone d’étalonnage"],
        ["MicHelp"] = ["Place it where you listen. Calibration briefly pauses the source and measures each speaker.", "Posicione-o onde você escuta. A calibração pausa brevemente a fonte e mede cada caixa.", "Colócalo donde escuchas. La calibración pausa brevemente la fuente y mide cada altavoz.", "Placez-le au point d’écoute. L’étalonnage suspend brièvement la source et mesure chaque enceinte."],
        ["MaintainSync"] = ["Maintain speaker alignment", "Manter as caixas sincronizadas", "Mantener los altavoces sincronizados", "Maintenir les enceintes synchronisées"],
        ["MaintainSyncHelp"] = ["Checks with a built-in or USB microphone after connecting or reconnecting, once the source has been quiet for 10 seconds. Playback takes priority when it resumes.", "Confere pelo microfone integrado ou USB depois de conectar ou reconectar, quando a fonte fica em silêncio por 10 segundos. A reprodução tem prioridade ao voltar.", "Comprueba con un micrófono integrado o USB tras conectar o reconectar, cuando la fuente lleva 10 segundos en silencio. La reproducción tiene prioridad al volver.", "Vérifie avec un micro intégré ou USB après une connexion ou reconnexion, quand la source est silencieuse depuis 10 secondes. La reprise de la lecture est prioritaire."],
        ["AutoChecking"] = ["Checking speaker alignment with the microphone…", "Verificando o alinhamento das caixas pelo microfone…", "Comprobando la sincronización con el micrófono…", "Vérification de la synchronisation avec le micro…"],
        ["ProbeNotDetected"] = ["The microphone missed the test on one or more speakers. Check the microphone and speaker volume. The previous timing was kept.", "O microfone não detectou o teste em uma ou mais caixas. Confira o microfone e o volume das caixas. O ajuste anterior foi mantido.", "El micrófono no detectó la prueba en todos los altavoces. Comprueba el micrófono y el volumen. Se conservó el ajuste anterior.", "Le micro n’a pas détecté le test sur toutes les enceintes. Vérifiez le micro et le volume. Le réglage précédent a été conservé."],
        ["ProbeMissingOutputs"] = ["The microphone missed the test on {0}. Check the microphone and speaker volume. The previous timing was kept.", "O microfone não detectou o teste em {0}. Confira o microfone e o volume das caixas. O ajuste anterior foi mantido.", "El micrófono no detectó la prueba en {0}. Comprueba el micrófono y el volumen. Se conservó el ajuste anterior.", "Le micro n’a pas détecté le test sur {0}. Vérifiez le micro et le volume. Le réglage précédent a été conservé."],
        ["ProbeUnstable"] = ["The speakers' relative delay changed during the test. The previous timing was kept.", "A diferença de atraso mudou durante o teste. O ajuste anterior foi mantido.", "La diferencia de retraso cambió durante la prueba. Se conservó el ajuste anterior.", "L’écart de délai a changé pendant le test. Le réglage précédent a été conservé."],
        ["ProbeRouteLost"] = ["A playback device stopped during calibration. The previous timing was kept.", "Uma saída parou durante a calibração. O ajuste anterior foi mantido.", "Una salida se detuvo durante la calibración. Se conservó el ajuste anterior.", "Une sortie s’est arrêtée pendant l’étalonnage. Le réglage précédent a été conservé."],
        ["SavedDelayLabel"] = ["Saved · check pending", "Salvo · falta verificar", "Guardado · pendiente de verificar", "Enregistré · à vérifier"],
        ["Calibrate"] = ["Auto calibrate", "Calibrar automaticamente", "Calibración automática", "Étalonner automatiquement"],
        ["ListenTest"] = ["Listen to test", "Ouvir teste", "Escuchar prueba", "Écouter le test"],
        ["Outputs"] = ["Output devices", "Dispositivos de saída", "Dispositivos de salida", "Périphériques de sortie"],
        ["OutputsHelp"] = ["Select the speakers that should play together.", "Selecione as caixas que devem tocar juntas.", "Selecciona los altavoces que deben sonar juntos.", "Sélectionnez les enceintes qui doivent jouer ensemble."],
        ["Refresh"] = ["Refresh devices", "Atualizar dispositivos", "Actualizar dispositivos", "Actualiser les périphériques"],
        ["NoOutputs"] = ["No playback devices found. Connect your speakers and refresh.", "Nenhuma saída encontrada. Conecte suas caixas e atualize.", "No se encontraron salidas. Conecta los altavoces y actualiza.", "Aucune sortie détectée. Connectez les enceintes puis actualisez."],
        ["Volume"] = ["Volume", "Volume", "Volumen", "Volume"],
        ["ManualTrim"] = ["Manual trim", "Ajuste manual", "Ajuste manual", "Réglage manuel"],
        ["ManualTrimHelp"] = ["Adds or subtracts delay relative to the automatic value.", "Aumenta ou diminui o atraso em relação ao valor automático.", "Suma o resta retraso respecto al valor automático.", "Ajoute ou retire du délai par rapport à la valeur automatique."],
        ["Earlier"] = ["Earlier by 1 ms", "Adiantar 1 ms", "Adelantar 1 ms", "Avancer de 1 ms"],
        ["Later"] = ["Later by 1 ms", "Atrasar 1 ms", "Retrasar 1 ms", "Retarder de 1 ms"],
        ["AutomaticDelay"] = ["Automatic delay", "Atraso automático", "Retraso automático", "Délai automatique"],
        ["TotalDelay"] = ["Applied delay", "Atraso aplicado", "Retraso aplicado", "Délai appliqué"],
        ["SignalLevel"] = ["Audio level", "Nível de áudio", "Nivel de audio", "Niveau audio"],
        ["EstimateLabel"] = ["Estimated", "Estimado", "Estimado", "Estimé"],
        ["MeasuredLabel"] = ["Measured", "Medido", "Medido", "Mesuré"],
        ["FailedLabel"] = ["Playback unavailable", "Reprodução indisponível", "Reproducción no disponible", "Lecture indisponible"],
        ["EngineDetails"] = ["Drift {0:+0;-0;0} ppm · Buffer {1:0} ms · Queue gaps {2} · Windows delays over 100 ms {3}", "Desvio {0:+0;-0;0} ppm · Buffer {1:0} ms · Faltas na fila {2} · Atrasos do Windows acima de 100 ms {3}", "Deriva {0:+0;-0;0} ppm · Búfer {1:0} ms · Faltas en la cola {2} · Retrasos de Windows superiores a 100 ms {3}", "Dérive {0:+0;-0;0} ppm · Tampon {1:0} ms · Manques dans la file {2} · Retards Windows supérieurs à 100 ms {3}"],
        ["RouteDiagnostics"] = ["Capture gaps {0} · Coordinated restarts {1}", "Lacunas de captura {0} · Retomadas coordenadas {1}", "Pausas de captura {0} · Reanudaciones coordinadas {1}", "Coupures de capture {0} · Reprises coordonnées {1}"],
        ["Equalizer"] = ["Equalizer", "Equalizador", "Ecualizador", "Égaliseur"],
        ["EqTarget"] = ["Apply to", "Aplicar a", "Aplicar a", "Appliquer à"],
        ["EqMode"] = ["Band count", "Número de bandas", "Número de bandas", "Nombre de bandes"],
        ["Simple"] = ["Simple · 3 bands", "Simples · 3 bandas", "Sencillo · 3 bandas", "Simple · 3 bandes"],
        ["Medium"] = ["Medium · 10 bands", "Médio · 10 bandas", "Medio · 10 bandas", "Moyen · 10 bandes"],
        ["Advanced"] = ["Advanced · 31 bands", "Avançado · 31 bandas", "Avanzado · 31 bandas", "Avancé · 31 bandes"],
        ["Reset"] = ["Reset", "Zerar", "Restablecer", "Réinitialiser"],
        ["Import"] = ["Import", "Importar", "Importar", "Importer"],
        ["Export"] = ["Export", "Exportar", "Exportar", "Exporter"],
        ["PresetDialogName"] = ["MultiSong equalizer preset", "Preset de equalização do MultiSong", "Preajuste de ecualizador de MultiSong", "Préréglage d’égaliseur MultiSong"],
        ["Start"] = ["Start routing", "Iniciar reprodução", "Iniciar enrutamiento", "Démarrer le routage"],
        ["Stop"] = ["Stop routing", "Parar reprodução", "Detener enrutamiento", "Arrêter le routage"],
        ["Cancel"] = ["Cancel", "Cancelar", "Cancelar", "Annuler"],
        ["Idle"] = ["Ready to route audio", "Pronto para reproduzir", "Listo para enrutar audio", "Prêt à acheminer l’audio"],
        ["Routing"] = ["Routing to {0} output(s)", "Reproduzindo em {0} saída(s)", "Enrutando a {0} salida(s)", "Routage vers {0} sortie(s)"],
        ["SourceRequired"] = ["Choose a capture device.", "Escolha um dispositivo de captura.", "Selecciona un dispositivo de captura.", "Choisissez un périphérique de capture."],
        ["OutputsRequired"] = ["Select at least one output device.", "Selecione pelo menos um dispositivo de saída.", "Selecciona al menos un dispositivo de salida.", "Sélectionnez au moins un périphérique de sortie."],
        ["SourceConflict"] = ["Choose a capture device that is not selected as an output.", "Escolha um dispositivo de captura que não esteja selecionado como saída.", "Elige un dispositivo de captura que no esté seleccionado como salida.", "Choisissez un périphérique de capture qui n’est pas sélectionné comme sortie."],
        ["MixerFailed"] = ["Windows Volume Mixer could not open.", "Não foi possível abrir o Mixer de Volume do Windows.", "No se pudo abrir el mezclador de volumen de Windows.", "Le mélangeur de volume de Windows n’a pas pu s’ouvrir."],
        ["DevicesFailed"] = ["Windows audio devices could not be listed.", "Não foi possível listar os dispositivos de áudio do Windows.", "No se pudieron enumerar los dispositivos de audio de Windows.", "Impossible de répertorier les périphériques audio Windows."],
        ["RouteFailed"] = ["Audio routing could not start. Check the selected devices and refresh.", "Não foi possível iniciar a reprodução. Verifique os dispositivos selecionados e atualize.", "No se pudo iniciar el enrutamiento. Comprueba los dispositivos seleccionados y actualiza.", "Impossible de démarrer le routage. Vérifiez les périphériques sélectionnés puis actualisez."],
        ["OutputRouteFailed"] = ["Windows could not open {0} ({1}). Check its connection and refresh devices.", "O Windows não conseguiu abrir {0} ({1}). Verifique a conexão e atualize os dispositivos.", "Windows no pudo abrir {0} ({1}). Comprueba la conexión y actualiza los dispositivos.", "Windows n’a pas pu ouvrir {0} ({1}). Vérifiez sa connexion puis actualisez les périphériques."],
        ["BluetoothRouteFailed"] = ["Windows could not open {0} alongside the other Bluetooth outputs ({1}). Try it alone to check the connection.", "O Windows não conseguiu abrir {0} junto com as outras saídas Bluetooth ({1}). Teste essa saída sozinha para verificar a conexão.", "Windows no pudo abrir {0} junto con las otras salidas Bluetooth ({1}). Pruébala sola para comprobar la conexión.", "Windows n’a pas pu ouvrir {0} avec les autres sorties Bluetooth ({1}). Essayez cette sortie seule pour vérifier sa connexion."],
        ["RouteInterrupted"] = ["One or more outputs stopped playing. Check the connection or refresh devices.", "Uma ou mais saídas pararam. Verifique a conexão ou atualize os dispositivos.", "Una o más salidas dejaron de reproducir. Comprueba la conexión o actualiza los dispositivos.", "Une ou plusieurs sorties se sont arrêtées. Vérifiez la connexion ou actualisez les périphériques."],
        ["Calibrating"] = ["Measuring acoustic delay…", "Medindo o atraso acústico…", "Midiendo el retraso acústico…", "Mesure du délai acoustique…"],
        ["Testing"] = ["Playing the alignment test…", "Reproduzindo o teste de sincronização…", "Reproduciendo la prueba de sincronización…", "Lecture du test de synchronisation…"],
        ["TestFinished"] = ["Alignment test finished.", "Teste de sincronização concluído.", "Prueba de sincronización terminada.", "Test de synchronisation terminé."],
        ["CalibrationFinished"] = ["Delays applied · variation {0:0.0} ms", "Atrasos aplicados · variação de {0:0.0} ms", "Retrasos aplicados · variación de {0:0.0} ms", "Délais appliqués · variation de {0:0.0} ms"],
        ["CalibrationFailed"] = ["Could not measure both outputs reliably. Check the selected microphone and speaker levels.", "Não foi possível medir as saídas com confiança. Verifique o microfone e o volume das caixas.", "No se pudieron medir las salidas de forma fiable. Comprueba el micrófono y el volumen de los altavoces.", "La mesure des sorties a échoué. Vérifiez le microphone sélectionné et le volume des enceintes."],
        ["TestFailed"] = ["The alignment test could not play.", "Não foi possível tocar o teste de sincronização.", "No se pudo reproducir la prueba de sincronización.", "Impossible de lire le test de synchronisation."],
        ["ProbeMissing"] = ["Alignment audio is missing from this build.", "O áudio de sincronização não está disponível nesta versão.", "Falta el audio de sincronización en esta versión.", "Le fichier audio de synchronisation manque dans cette version."],
        ["ChooseWaveButton"] = ["Choose test WAV", "Escolher WAV de teste", "Elegir WAV de prueba", "Choisir un WAV de test"],
        ["ChooseWave"] = ["Choose a test sound up to 3 seconds", "Escolher um som de teste de até 3 segundos", "Elegir un sonido de prueba de hasta 3 segundos", "Choisir un son de test de 3 secondes maximum"],
        ["TestWaveSelected"] = ["Test WAV selected.", "WAV de teste selecionado.", "WAV de prueba seleccionado.", "WAV de test sélectionné."],
        ["WaveAudio"] = ["WAV audio", "Áudio WAV", "Audio WAV", "Audio WAV"],
        ["MicrophoneRequired"] = ["Choose a microphone for acoustic calibration.", "Escolha um microfone para a calibração acústica.", "Elige un micrófono para la calibración acústica.", "Choisissez un microphone pour l’étalonnage acoustique."],
        ["CalibrationOutputsRequired"] = ["Select at least two outputs to calibrate.", "Selecione pelo menos duas saídas para calibrar.", "Selecciona al menos dos salidas para calibrar.", "Sélectionnez au moins deux sorties à étalonner."],
        ["Cancelled"] = ["Test cancelled.", "Teste cancelado.", "Prueba cancelada.", "Test annulé."],
        ["PresetImported"] = ["Equalizer preset imported.", "Preset de equalização importado.", "Preajuste de ecualizador importado.", "Préréglage d’égaliseur importé."],
        ["PresetExported"] = ["Equalizer preset exported.", "Preset de equalização exportado.", "Preajuste de ecualizador exportado.", "Préréglage d’égaliseur exporté."],
        ["ImportFailed"] = ["This equalizer preset could not be imported.", "Não foi possível importar este preset de equalização.", "No se pudo importar este preajuste de ecualizador.", "Impossible d’importer ce préréglage d’égaliseur."],
        ["ExportFailed"] = ["The equalizer preset could not be saved.", "Não foi possível salvar o preset de equalização.", "No se pudo guardar el preajuste de ecualizador.", "Impossible d’enregistrer le préréglage d’égaliseur."],
        ["SettingsFailed"] = ["MultiSong settings could not be saved.", "Não foi possível salvar as configurações do MultiSong.", "No se pudo guardar la configuración de MultiSong.", "Impossible d’enregistrer les paramètres de MultiSong."]
    };

    private static int currentIndex;
    private static ResourceDictionary? dictionary;

    internal static LanguageOption Current => Languages[currentIndex];

    internal static void SetLanguage(string? code)
    {
        for (int index = 0; index < Languages.Count; index++)
        {
            if (!string.Equals(code, Languages[index].Code, StringComparison.OrdinalIgnoreCase))
                continue;
            currentIndex = index;
            break;
        }

        CultureInfo culture = CultureInfo.GetCultureInfo(Current.Culture);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        var replacement = new ResourceDictionary();
        foreach (var entry in Entries)
            replacement.Add(entry.Key, entry.Value[currentIndex]);

        var resources = Application.Current.Resources.MergedDictionaries;
        if (dictionary is not null)
            resources.Remove(dictionary);
        resources.Add(replacement);
        dictionary = replacement;
    }

    internal static string Format(string key, params object[] arguments)
    {
        return string.Format(CultureInfo.CurrentCulture, Entries[key][currentIndex], arguments);
    }
}
