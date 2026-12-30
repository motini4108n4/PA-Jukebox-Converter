using AdventureExport;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AdventureUnified {
static class Entry {
    static int HeadlessDirectUi(string input,string number,string directory) {
        directory=Path.GetFullPath(directory);
        int n;
        if(Directory.Exists(directory) || File.Exists(directory) || !Int32.TryParse(number,out n)) return 2;
        Directory.CreateDirectory(directory);
        try {
            string wave=null,key=null,proof=null;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            using(var form=new AdventureNativeReview.DmaForm(delegate(string a,string b,string c) { wave=a; key=b; proof=c; })) {
                form.DiagnosticStartDirect(input,Path.Combine(directory,"capture"),n);
                var timer=Stopwatch.StartNew();
                while(form.DiagnosticRunning && timer.Elapsed.TotalSeconds<1200) { Application.DoEvents(); Thread.Sleep(25); }
                if(form.DiagnosticRunning) {
                    form.DiagnosticStop();
                    while(form.DiagnosticRunning && timer.Elapsed.TotalSeconds<1260) { Application.DoEvents(); Thread.Sleep(25); }
                }
                bool ok=!form.DiagnosticRunning && !String.IsNullOrEmpty(wave) && File.Exists(proof) &&
                    File.ReadAllText(proof).Contains("\"SelectedDirectPathVerified\":true");
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,Selector=n,
                    Status=form.DiagnosticStatus,Scope="Unshown DMA form capture action; visual layout unverified." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static int HeadlessDmaBatch(string review,string directory) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(var form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                var batch=form.DiagnosticDmaBatchList(review,Path.Combine(directory,"converted"));
                var result=GuiWorker.Run(batch,CancellationToken.None,delegate(Result r) {});
                bool ok=result.Length>0 && result.All(r=>r.State=="ok");
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,Count=result.Length,Results=result,
                    Scope="Unshown batch import and parallel worker. Visual layout unverified." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static int HeadlessDmaPhase(string review,string directory) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory)) return 2;
        Directory.CreateDirectory(directory);
        try {
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            using(var form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                var batch=form.DiagnosticDmaPhase(review,Path.Combine(directory,"converted"));
                var result=GuiWorker.Run(batch,CancellationToken.None,delegate(Result r) {});
                bool ok=result.Length==1 && result[0].State=="ok" && batch.Tracks[0].DmaUsePhaseAnchor;
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,Results=result,
                    Scope="Unshown phase checkbox, import and export worker. Visual layout unverified." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static int HeadlessDma(string review,string directory) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(var form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                var batch=form.DiagnosticDmaBatch(review,Path.Combine(directory,"converted"));
                var result=GuiWorker.Run(batch,CancellationToken.None,delegate(Result r) {});
                bool ok=result.Length==1 && result[0].State=="ok" &&
                    !String.IsNullOrWhiteSpace(batch.Tracks[0].DmaReviewDirectory);
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,Results=result,
                    Scope="Unshown DMA form, imported batch and conversion worker. Visual layout unverified." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static int HeadlessFirstBatch(string input,string output) {
        try {
            string dir=Path.GetDirectoryName(Path.GetFullPath(input));
            if(!String.Equals(Path.GetFileName(input),"v22-first-pass-summary.json",StringComparison.OrdinalIgnoreCase)) return 2;
            using(var form=new AdventureReview.BatchEvidenceForm(Path.Combine(dir,"v22-batch-summary.json"))) {
                if(!form.HasFirstPassEvidence) return 1;
                AdventureReview.FirstPassBatchReview.Write(input,output);
            }
            return 0;
        } catch { return 1; }
    }
    static int HeadlessLoopTargets(string input,string output) {
        try { AdventureReview.LoopTargetReview.Write(input,output); return 0; } catch { return 1; }
    }
    static int HeadlessRenderReview(string input,string output) {
        try { AdventureReview.RenderEvidenceReview.Write(input,output); return 0; } catch { return 1; }
    }
    static int HeadlessBatchReview(string input,string output) {
        try {
            using(var form=new AdventureReview.BatchEvidenceForm(input)) {
                if(form.EntryCount!=30) return 1;
                AdventureReview.BatchEvidenceReview.Write(input,output);
            }
            return 0;
        } catch { return 1; }
    }
    static int HeadlessControlAudit(string positive,string muted,string output) {
        try { AdventureReview.BusControlReview.Write(positive,muted,output); return 0; } catch { return 1; }
    }
    static int HeadlessTerminalAudit(string directory,string output) {
        try { AdventureReview.TerminalAccountingReview.Write(directory,output); return 0; } catch { return 1; }
    }
    static int HeadlessVoiceAnchorAudit(string directory,string output) {
        try { AdventureReview.VoiceAnchorReview.Write(directory,output); return 0; }
        catch { return 1; }
    }
    static int HeadlessBoundaryAudit(string directory,string output) {
        try { AdventureReview.BoundaryContinuityReview.Write(directory,output); return 0; }
        catch { return 1; }
    }
    static int HeadlessMarkerAudit(string directory,string output) {
        try { AdventureReview.MarkerReview.Write(directory,output); return 0; }
        catch { return 1; }
    }
    static int HeadlessTrackLoopAudit(string directory,string output) {
        try { AdventureReview.TrackLoopReview.Write(directory,output); return 0; }
        catch { return 1; }
    }
    static int HeadlessBusAudit(string directory,string output) {
        try { AdventureReview.BusAccountingReview.Write(directory,output); return 0; }
        catch { return 1; }
    }
    static int HeadlessNativeAudit(string index,string output) {
        if(!Directory.Exists(index) || File.Exists(output) || Directory.Exists(output)) return 2;
        try {
            using(var p=AdventureNativeReview.NativeCaptureForm.StartAudit(index,output)) {
                p.WaitForExit(); return p.ExitCode==0 && File.Exists(output)?0:1;
            }
        } catch { return 1; }
    }
    static int HeadlessNativeImport(string directory,string proof) {
        directory=Path.GetFullPath(directory); proof=Path.GetFullPath(proof);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(proof)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                Batch batch=form.DiagnosticNativeBatch(proof,Path.Combine(directory,"output"));
                Result[] result=GuiWorker.Run(batch,CancellationToken.None,null);
                bool ok=result.Length==1 && result[0].State=="ok";
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,Results=result,
                    Scope="Unshown GUI native proof import and actual export worker." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static int HeadlessNativeCheck(string directory,string input) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(input)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                bool ok=form.DiagnosticNativeReview(input);
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,
                    Scope="Unshown native selector and actual GUI import; loop and isolation remain unverified." }));
                return ok?0:1;
            }
        } catch(Exception ex) { NewText(Path.Combine(directory,"error.txt"),ex.ToString()); return 1; }
    }
    static int HeadlessEditionCheck(string directory,string input,string wad,string app) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(input)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                bool ok=form.DiagnosticEditionCheck(input,wad,app);
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,
                    Scope="Unshown form, three edition catalogs, title spellings, mismatch rejection and batch construction." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static void NewText(string path,string text) {
        using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(StreamWriter w=new StreamWriter(f)) w.Write(text);
    }
    // Exercise the form's actual batch builder and worker without showing a window.
    static int HeadlessCheck(string directory,string input) {
        directory=Path.GetFullPath(directory); input=Path.GetFullPath(input);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(input)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                form.DiagnosticLoad(input);
                form.DiagnosticLanguage(0); string japanese=form.DiagnosticLanguages();
                form.DiagnosticTitleLanguage(1); string independent=form.DiagnosticLanguages();
                Batch batch=form.BuildBatch();
                int events=0;
                Result[] results=GuiWorker.Run(batch,CancellationToken.None,delegate(Result r) { Interlocked.Increment(ref events); });
                bool ok=results.Length>0 && results.All(r=>r.State=="ok") && events==results.Length && japanese!=independent;
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new {
                    Passed=ok, Results=results, ProgressEvents=events, InitialLanguages=japanese,
                    IndependentLanguages=independent, Scope="Unshown form, actual batch builder and worker; no visual inspection."
                }));
                return ok?0:1;
            }
        } catch(Exception e) {
            NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1;
        }
    }
    static int HeadlessCatalogCheck(string directory) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(ScenePicker picker=new ScenePicker(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","scene-catalog.json"))) {
                var titles=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<EditionTitles>(
                    File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","editions","WPAJ","titles.json")));
                EditionTitle elder=titles.entries.FirstOrDefault(t=>t.sequence_key=="ev_3");
                SceneEntry menu=picker.FindEntry("sequence-sys_menu"), beach=picker.FindEntry("sequence-sys_map"),
                    pending=picker.FindEntry("sequence-ev_3");
                bool ok=picker.EntryCount==30 && menu!=null && beach!=null && pending!=null && elder!=null &&
                    menu.title_candidate=="トップメニュー" && beach.title_candidate=="ポケモンビーチ" &&
                    elder.kanji=="ヤドキング長老倒れる" && elder.kana=="ヤドキングちょうろうたおれる" &&
                    elder.title_status=="user_name_confirmed" && picker.FindEntry("sequence-me_wave_m")==null &&
                    picker.FindEntry("sequence-no_sound")==null && picker.SelectEntry("sequence-ev_3");
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok, Entries=picker.EntryCount,
                    Scope="Unshown picker and title statuses; scene and audio verification unchanged." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static int HeadlessLoopCheck(string directory,string input,string start,string end) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(input)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                bool ok=form.DiagnosticFindLoop(input,Int64.Parse(start),Int64.Parse(end));
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,
                    Scope="Unshown form, actual loop-search action and PCM comparison." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static int HeadlessOneShotCheck(string directory,string input) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(input)) return 2;
        Directory.CreateDirectory(directory);
        try {
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                bool ok=form.DiagnosticOneShot(input) && form.DiagnosticCatalogOneShot(input);
                NewText(Path.Combine(directory,"report.json"),Pipeline.Json(new { Passed=ok,
                    Scope="Unshown form, positive one-shot evidence and status gates." }));
                return ok?0:1;
            }
        } catch(Exception e) { NewText(Path.Combine(directory,"error.txt"),e.ToString()); return 1; }
    }
    static void Snapshot(Form form,string path) {
        Application.DoEvents();
        using(Bitmap bitmap=new Bitmap(form.Width,form.Height)) {
            form.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));
            using(FileStream stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                bitmap.Save(stream,ImageFormat.Png);
        }
    }
    static int Check(string directory,string input) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory)) return 2;
        Directory.CreateDirectory(directory);
        try {
            string settings=Path.Combine(directory,"settings.json");
            string independent;
            Batch batch;
            bool catalogSelection;
            using(UnifiedForm form=new UnifiedForm(settings)) {
                form.ShowInTaskbar=false; form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(-30000,-30000); form.Show(); Application.DoEvents();
                form.DiagnosticLoad(input);
                for(int i=0;i<5;i++) {
                    form.DiagnosticLanguage(i);
                    Snapshot(form,Path.Combine(directory,"ui-"+Language.Codes[i]+".png"));
                }
                form.DiagnosticLanguage(1); form.DiagnosticScroll(530);
                Snapshot(form,Path.Combine(directory,"ui-en-details.png"));
                form.DiagnosticLanguage(0); form.DiagnosticTitleLanguage(1);
                independent=form.DiagnosticLanguages(); batch=form.BuildBatch();
                using(ScenePicker picker=new ScenePicker(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","scene-catalog.json")))
                    catalogSelection=form.DiagnosticCheckCatalog(picker.FindEntry("sequence-sys_menu")) &&
                        form.DiagnosticCheckCatalog(picker.FindEntry("sequence-dun_forest"));
                form.DiagnosticSave(); form.Close();
            }
            string restored;
            using(UnifiedForm form=new UnifiedForm(settings)) restored=form.DiagnosticLanguages();
            int sceneCount, referenceCount;
            using(ScenePicker picker=new ScenePicker(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","scene-catalog.json"))) {
                sceneCount=picker.EntryCount; referenceCount=picker.ReferenceCount; picker.ShowInTaskbar=false; picker.StartPosition=FormStartPosition.Manual;
                picker.Location=new Point(-30000,-30000); picker.Show(); Application.DoEvents();
                SceneEntry beach=picker.FindEntry("sequence-sys_map");
                if(beach==null || beach.title_candidate!="ポケモンビーチ" || beach.title_status!="user_listening_confirmed" ||
                   beach.game_song_id!=null || String.IsNullOrWhiteSpace(beach.static_index_evidence) ||
                   !beach.static_index_evidence.Contains("AX"))
                    throw new InvalidDataException("Beach title status validation failed.");
                SceneEntry sceneHint=picker.FindEntry("sequence-ev_5");
                if(sceneHint==null || sceneHint.title_candidate!="ツボツボ救出メンバー集合" || sceneHint.title_status!="scene_hint_only" || sceneHint.game_song_id!=null)
                    throw new InvalidDataException("Scene-derived title status validation failed.");
                SceneEntry menu=picker.FindEntry("sequence-sys_menu");
                if(beach.wave_reference_counts==null || beach.wave_reference_counts.shared_excluded<=0 ||
                   menu==null || menu.wave_reference_counts==null || menu.wave_reference_counts.slots!=29)
                    throw new InvalidDataException("Wave reference evidence validation failed.");
                if(menu==null || menu.game_song_id!=null || String.IsNullOrWhiteSpace(menu.static_index_evidence) ||
                   !menu.static_index_evidence.Contains("AX"))
                    throw new InvalidDataException("AX timing evidence validation failed.");
                if(!picker.SelectEntry("sequence-ev_5") || !picker.EvidenceText.Contains("48000"))
                    throw new InvalidDataException("Exploration scene evidence validation failed.");
                if(!picker.SelectEntry("sequence-sys_map")) throw new InvalidDataException("Beach selection failed.");
                Snapshot(picker,Path.Combine(directory,"ui-scenes.png"));
                SceneEntry dungeon=picker.FindEntry("sequence-dun_forest");
                if(dungeon==null || dungeon.selected_run_evidence==null ||
                   dungeon.selected_run_evidence.return_matches!=195 ||
                   dungeon.selected_run_evidence.sample_exact_loop_verified ||
                   dungeon.selected_run_evidence.complete_bgm_isolation_verified)
                    throw new InvalidDataException("Selected-run evidence validation failed.");
                if(dungeon==null || dungeon.title_candidate!="あやしのおか" || dungeon.title_status!="scene_hint_only" ||
                   dungeon.game_song_id!=null || !dungeon.usage.Any(u=>u.scene_status=="observed" && u.music_status=="inferred") ||
                   dungeon.sequence_ax_evidence==null || dungeon.sequence_ax_evidence.return_candidate==null ||
                   dungeon.sequence_ax_evidence.sample_exact_loop_verified || dungeon.sequence_ax_evidence.isolated_bgm_verified ||
                   dungeon.visual_ax_evidence==null || dungeon.visual_ax_evidence.Length!=3 ||
                   dungeon.runtime_lookup_dispatch==null || dungeon.runtime_lookup_dispatch.start_dispatches<1 ||
                   !picker.SelectEntry("sequence-dun_forest"))
                    throw new InvalidDataException("Dungeon scene evidence validation failed.");
                if(!picker.EvidenceText.Contains("7 · 5/12") || !picker.EvidenceText.Contains("100080") ||
                   !picker.EvidenceText.Contains("49200") || !picker.EvidenceText.Contains("v9 · 48000"))
                    throw new InvalidDataException("Runtime coverage display validation failed.");
                if(picker.StackEntryCount<1 || !picker.SelectEntry(picker.FirstStackEntryId) ||
                   !picker.EvidenceText.Contains(Language.Get("dispatch-stack")))
                    throw new InvalidDataException("Dispatch stack display validation failed.");
                if(!picker.SelectEntry("sequence-sys_menu") || !picker.EvidenceText.Contains(Language.Get("static-name-match")))
                    throw new InvalidDataException("Static call argument display validation failed.");
                if(!picker.SelectEntry("sequence-endroll") || !picker.EvidenceText.Contains(Language.Get("static-name-match")) ||
                   picker.EvidenceText.Contains(Language.Get("dispatch-stack")))
                    throw new InvalidDataException("Static-only call display validation failed.");
                Snapshot(picker,Path.Combine(directory,"ui-dispatch-stack.png"));
                picker.SelectEntry("sequence-dun_forest");
                Snapshot(picker,Path.Combine(directory,"ui-dungeon.png")); picker.Close();
            }
            using(FloorInspector floor=new FloorInspector(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","floor-candidates.csv"))) {
                if(floor.RecordCount!=3612 || floor.ListCount!=100 || !floor.SelectList(99) || floor.VisibleRows<1 ||
                   !floor.SelectList(34) || floor.SelectedName!="あやしのおか" || floor.ReferenceRows<1)
                    throw new InvalidDataException("Floor candidate validation failed.");
                floor.ShowInTaskbar=false; floor.StartPosition=FormStartPosition.Manual; floor.Location=new Point(-30000,-30000);
                floor.Show(); Application.DoEvents(); Snapshot(floor,Path.Combine(directory,"ui-floors.png")); floor.Close();
            }
            using(ReferenceBrowser browser=new ReferenceBrowser(ReferenceIndex.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","reference-crosswalk.json")))) {
                if(browser.EntryCount!=referenceCount || referenceCount<1) throw new InvalidDataException("Reference browser validation failed.");
                browser.ShowInTaskbar=false; browser.StartPosition=FormStartPosition.Manual; browser.Location=new Point(-30000,-30000);
                browser.Show(); Application.DoEvents(); Snapshot(browser,Path.Combine(directory,"ui-reference.png")); browser.Close();
            }
            if(independent!="ja/en" || restored!=independent || !Language.Complete() ||
                batch.Tracks.Length!=1 || batch.Tracks[0].Status!="unconfirmed" || sceneCount<1 || !catalogSelection)
                throw new InvalidDataException("UI state validation failed.");
            File.WriteAllText(Path.Combine(directory,"report.json"),Pipeline.Json(new {
                Result="passed", Languages=Language.Codes, Independent=independent, Restored=restored,
                TrackStatus=batch.Tracks[0].Status, Format=batch.Format, ToolsBundled=File.Exists(batch.Ffmpeg)&&File.Exists(batch.MetadataWriter),
                  Screenshots=11, FloorCandidateRecords=3612, FloorCandidateLists=100, SceneEntries=sceneCount, ReferenceRecords=referenceCount, BeachTitleUserConfirmed=true,
                NamedFloorHints=100, NamedForestReferenceDisplayed=true, RuntimeCoverageDisplayed=true,
                CandidateNotAutoExported=catalogSelection, InputKind="provided diagnostic file"
            }));
            return 0;
        } catch(Exception ex) {
            File.WriteAllText(Path.Combine(directory,"error.txt"),ex.ToString()); return 1;
        }
    }
    static int CatalogTagCheck(string directory,string audio) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(audio)) return 2;
        Directory.CreateDirectory(directory);
        try {
            Batch batch;
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json")))
                batch=form.DiagnosticCatalogTag(audio,Path.Combine(directory,"export"));
            Result[] result=Pipeline.Run(batch,CancellationToken.None,null);
            if(result.Length!=1 || result[0].State!="ok") throw new InvalidDataException("Tag export failed.");
            File.WriteAllText(Path.Combine(directory,"report.json"),Pipeline.Json(new {
                Passed=true, Title=batch.Tracks[0].Title, Status=batch.Tracks[0].Status, NumericIdVerified=false,
                CompleteIsolationVerified=false, Result=result[0].State
            }));
            return 0;
        } catch(Exception ex) { File.WriteAllText(Path.Combine(directory,"error.txt"),ex.ToString()); return 1; }
    }
    static int SequenceUiCheck(string directory,string wad,string source,bool beach=false) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(wad) || !File.Exists(source)) return 2;
        Directory.CreateDirectory(directory);
        try {
            bool ok;
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                form.ShowInTaskbar=false; form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(-30000,-30000); form.Show(); Application.DoEvents();
                ok=form.DiagnosticSequencePreset(Path.GetFullPath(wad),Path.Combine(directory,"export"),beach,Path.GetFullPath(source));
                form.DiagnosticLanguage(0); Snapshot(form,Path.Combine(directory,"preset-ja.png"));
                form.DiagnosticLanguage(1); Snapshot(form,Path.Combine(directory,"preset-en.png"));
                form.Close();
            }
            bool titleConfirmed;
            Language.Current=0;
            using(ScenePicker picker=new ScenePicker(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","scene-catalog.json"))) {
                SceneEntry entry=picker.FindEntry("sequence-sys_menu");
                titleConfirmed=entry!=null && entry.title_candidate=="トップメニュー" &&
                    entry.title_status=="user_listening_confirmed" && !String.IsNullOrWhiteSpace(entry.title_evidence) &&
                    entry.game_song_id==null;
                picker.ShowInTaskbar=false; picker.StartPosition=FormStartPosition.Manual;
                picker.Location=new Point(-30000,-30000); picker.Show(); Application.DoEvents();
                titleConfirmed=titleConfirmed && picker.SelectEntry("sequence-sys_menu");
                Snapshot(picker,Path.Combine(directory,"catalog-title.png")); picker.Close();
            }
            ok=ok && titleConfirmed;
            File.WriteAllText(Path.Combine(directory,"report.json"),Pipeline.Json(new {
                Passed=ok, Preset=beach?"sys_map":"sys_menu", Status="inferred", GameNumericIdVerified=false,
                SampleExactLoopVerified=false, UserTitleConfirmed=titleConfirmed
            }));
            return ok?0:1;
        } catch(Exception ex) {
            File.WriteAllText(Path.Combine(directory,"error.txt"),ex.ToString()); return 1;
        }
    }
    static int RecordCheck(string directory,string wad,bool sequence=false,bool crop=false,bool beach=false,string source=null,bool estimated=false) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(wad)) return 2;
        Directory.CreateDirectory(directory);
        try {
            Batch batch;
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json")))
                batch=form.DiagnosticRecording(Path.GetFullPath(wad),Path.Combine(directory,"export"),
                    beach?740:sequence?116:90,sequence,crop,beach,source,estimated);
            Result[] result=Pipeline.Run(batch,CancellationToken.None,null);
            File.WriteAllText(Path.Combine(directory,"report.json"),Pipeline.Json(new {
                Results=result, Status=batch.Tracks[0].Status, RecordingDirectory=batch.Record.Directory,
                Note=sequence?"Sequence wave selection candidate; shared waves and exact loop remain unverified.":
                              "Mixed game output; song identity and isolation unverified."
            }));
            foreach(Result r in result) if(r.State!="ok" || !r.Peak.HasValue || r.Peak.Value==0) return 1;
            return 0;
        } catch(Exception ex) {
            File.WriteAllText(Path.Combine(directory,"error.txt"),ex.ToString()); return 1;
        }
    }
    static int CancelCheck(string directory,string input) {
        directory=Path.GetFullPath(directory);
        if(Directory.Exists(directory) || File.Exists(directory) || !File.Exists(input)) return 2;
        Directory.CreateDirectory(directory);
        try {
            bool partial=false, cancelled;
            using(UnifiedForm form=new UnifiedForm(Path.Combine(directory,"settings.json"))) {
                form.ShowInTaskbar=false; form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(-30000,-30000); form.Show(); Application.DoEvents();
                form.DiagnosticLoad(input); form.DiagnosticStartLongRender();
                Stopwatch timer=Stopwatch.StartNew();
                string output=Path.Combine(directory,"output");
                while(form.DiagnosticRunning && timer.Elapsed.TotalSeconds<30) {
                    Application.DoEvents();
                    if(Directory.Exists(output)) {
                        foreach(string d in Directory.GetDirectories(output,".adventure-*")) {
                            string f=Path.Combine(d,"rendered.wav");
                            try { if(File.Exists(f) && new FileInfo(f).Length>44) partial=true; } catch(IOException) {}
                        }
                    }
                    if(partial) { form.DiagnosticStop(); break; }
                    Thread.Sleep(10);
                }
                if(form.DiagnosticRunning && !partial) form.DiagnosticStop();
                while(form.DiagnosticRunning && timer.Elapsed.TotalSeconds<45) { Application.DoEvents(); Thread.Sleep(10); }
                cancelled=!form.DiagnosticRunning && form.DiagnosticState==Language.Get("cancelled");
                form.Close();
            }
            bool completed=Directory.Exists(Path.Combine(directory,"output")) &&
                Directory.GetFiles(Path.Combine(directory,"output"),"track-*").Length>0;
            File.WriteAllText(Path.Combine(directory,"report.json"),Pipeline.Json(new {
                PartialRenderObserved=partial, Cancelled=cancelled, CompletedOutputPresent=completed
            }));
            return partial && cancelled && !completed?0:1;
        } catch(Exception ex) {
            File.WriteAllText(Path.Combine(directory,"error.txt"),ex.ToString()); return 1;
        }
    }
    [STAThread]
    static int Main(string[] args) {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==4 && args[0]=="--dma-direct-ui-check") return HeadlessDirectUi(args[1],args[2],args[3]);
        if(args.Length==3 && args[0]=="--dma-phase-ui-check") return HeadlessDmaPhase(args[1],args[2]);
        if(args.Length==3 && args[0]=="--dma-batch-ui-check") return HeadlessDmaBatch(args[1],args[2]);
        if(args.Length==3 && args[0]=="--dma-ui-check") return HeadlessDma(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-first-batch") return HeadlessFirstBatch(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-logical-clock") {
            try {
                using(var form=new AdventureNativeReview.NativeCaptureForm(delegate(string a,string b,string c) {})) {
                    AdventureNativeReview.NativeCaptureForm.DiagnosticLogicalClock(args[1],args[2]);
                }
                return 0;
            } catch { return 1; }
        }
        if(args.Length==4 && args[0]=="--headless-sample-anchors") {
            try {
                using(var form=new AdventureNativeReview.NativeCaptureForm(delegate(string a,string b,string c) {})) {
                    AdventureNativeReview.NativeCaptureForm.DiagnosticSampleAnchors(args[1],args[2],args[3]);
                }
                return 0;
            } catch { return 1; }
        }
        if(args.Length==3 && args[0]=="--headless-loop-targets") return HeadlessLoopTargets(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-render-review") return HeadlessRenderReview(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-batch-review") return HeadlessBatchReview(args[1],args[2]);
        if(args.Length==4 && args[0]=="--headless-bus-control-audit") return HeadlessControlAudit(args[1],args[2],args[3]);
        if(args.Length==3 && args[0]=="--headless-terminal-audit") return HeadlessTerminalAudit(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-voice-anchor-audit") return HeadlessVoiceAnchorAudit(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-boundary-audit") return HeadlessBoundaryAudit(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-marker-audit") return HeadlessMarkerAudit(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-track-loop-audit") return HeadlessTrackLoopAudit(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-bus-audit") return HeadlessBusAudit(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-native-audit") return HeadlessNativeAudit(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-native-import") return HeadlessNativeImport(args[1],args[2]);
        if(args.Length==3 && args[0]=="--headless-native-check") return HeadlessNativeCheck(args[1],args[2]);
        if(args.Length==5 && args[0]=="--headless-edition-check") return HeadlessEditionCheck(args[1],args[2],args[3],args[4]);
        if(args.Length==3 && args[0]=="--headless-check") return HeadlessCheck(args[1],args[2]);
        if(args.Length==2 && args[0]=="--headless-catalog-check") return HeadlessCatalogCheck(args[1]);
        if(args.Length==5 && args[0]=="--headless-loop-check") return HeadlessLoopCheck(args[1],args[2],args[3],args[4]);
        if(args.Length==3 && args[0]=="--headless-oneshot-check") return HeadlessOneShotCheck(args[1],args[2]);
        if(args.Length==3 && args[0]=="--ui-check") return Check(args[1],args[2]);
        if(args.Length==3 && args[0]=="--catalog-tag-check") return CatalogTagCheck(args[1],args[2]);
        if(args.Length==4 && args[0]=="--sequence-ui-check") return SequenceUiCheck(args[1],args[2],args[3]);
        if(args.Length==4 && args[0]=="--scene-ui-check") return SequenceUiCheck(args[1],args[2],args[3],true);
        if(args.Length==3 && args[0]=="--record-check") return RecordCheck(args[1],args[2]);
        if(args.Length==4 && args[0]=="--sequence-record-check") return RecordCheck(args[1],args[2],true,false,false,args[3]);
        if(args.Length==4 && args[0]=="--sequence-crop-record-check") return RecordCheck(args[1],args[2],true,true,false,args[3]);
        if(args.Length==4 && args[0]=="--scene-record-check") return RecordCheck(args[1],args[2],true,false,true,args[3]);
        if(args.Length==4 && args[0]=="--candidate-record-check") return RecordCheck(args[1],args[2],true,false,false,args[3],true);
        if(args.Length==4 && args[0]=="--candidate-scene-check") return RecordCheck(args[1],args[2],true,false,true,args[3],true);
        if(args.Length==3 && args[0]=="--cancel-check") return CancelCheck(args[1],args[2]);
        if(args.Length!=0) return 2;
        Application.Run(new UnifiedForm(null)); return 0;
    }
}
}
