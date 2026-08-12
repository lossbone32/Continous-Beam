;;; ============================================================
;;; BM4.LSP
;;; Builds a Beam 4 ".bm4" (JSON) file from selected PERIstatics
;;; blocks (Dummy beam-properties, Pin Support, Fixed Support,
;;; DistributedLoad/TriangularLoad, Single Load).
;;;
;;; This is the Beam 4 counterpart to DSN.LSP (which targets
;;; DSNWinbeam's plain-text .beam format). Block-reading logic is
;;; carried over 1:1; only the OUTPUT format changes, plus a few
;;; unit/sign-convention differences noted inline.
;;;
;;; USAGE:
;;;   Command: BM4
;;;   1. Select the Dummy block, all Pin Support / Fixed Support
;;;      blocks, and all load blocks, then press Enter.
;;;   2. File is auto-named "<beam name>_<YYYY-MM-DD>_<HH-MM-SS>.bm4"
;;;      and saved into a "Beam4 Calculations" subfolder next to
;;;      your DWG (created automatically the first time; reused on
;;;      every later run for that same DWG) - no prompts.
;;;   3. After writing the file, BM4 auto-opens it via Windows'
;;;      normal ".bm4" file association (confirmed working - Beam 4
;;;      is a ClickOnce app, its .exe path changes every update, so
;;;      launching through the file association instead of a
;;;      hardcoded path is what stays reliable across updates). Set
;;;      *BM4-EXE-PATH* below only if you ever want to force a
;;;      specific install instead.
;;;
;;; ============================================================
;;; KNOWN-UNVERIFIED ASSUMPTIONS (read before relying on this!)
;;; ============================================================
;;; 1. GA (shear stiffness) - the Dummy block's raw PA/PE/PI/PW
;;;    fields have NO shear-stiffness data, so there's nothing to
;;;    derive GA from by default. If you need real GA for a section
;;;    (e.g. engineered timber/LVL with a catalog shear value), add
;;;    a "\GA=<value kN>" token to that block's DUMMY_DEF attribute
;;;    and the script will use it directly. Otherwise it writes
;;;    *BM4-DEFAULT-GA* (0.0 - no fabricated "999999" number) and
;;;    prints a warning every time that happens.
;;;    OPEN ITEM: Beam 4's Section Properties panel has a checkbox
;;;    next to GA (confirmed via screenshot 2026-08-03 - unchecking
;;;    it clears the GA field entirely in the UI). We still don't
;;;    have the actual .bm4 file from that unchecked state, only a
;;;    screenshot, so the exact JSON representation (null? field
;;;    removed? a separate boolean?) is still unconfirmed. TO
;;;    CONFIRM: uncheck GA in Beam 4, save, and send the .bm4 file
;;;    itself (not just a screenshot) - once we see the raw diff,
;;;    the 0.0 fallback above can be replaced with the real field.
;;;
;;; 2. EI (bending stiffness) - normally derived as
;;;    PE[N/mm^2]*PI[cm^4]*1e-5, reading "PE="/"PI=" from DUMMY_DEF
;;;    (falling back to plain "E="/"I=" if those aren't present,
;;;    since not every Dummy block necessarily uses the P-prefixed
;;;    catalog key names). If DUMMY_DEF has an explicit
;;;    "\EI=<value kNm2>" token, that's used directly instead (same
;;;    override mechanism as GA above).
;;;
;;; 3. SWeight (self-weight, kN/m) - not present in DUMMY_DEF at all
;;;    (no override token support yet, since no example has needed
;;;    it). Defaults to *BM4-DEFAULT-SWEIGHT* (0.0). Edit in Beam 4
;;;    if you want self-weight included, or tell me the attribute
;;;    name/units you'd want and I'll add the same override pattern.
;;;
;;; 3. "Single Load" direction - the old *_SF_D*/*_SF_U* naming that
;;;    encoded direction is gone. This script just passes the VALUE
;;;    attribute straight through as typed (positive = downward, to
;;;    match the sign convention in BEAM_SAMPLE.bm4's tloads). If
;;;    your drafters need an upward point load, they'd type a
;;;    negative VALUE. Flag me if that's not how "Single Load" is
;;;    meant to work.
;;;
;;; 4. ploads[] field names - CONFIRMED against a real Beam 4 export:
;;;    {"position": <mm>, "load": <kN>}. No longer a guess.
;;;
;;; 5. fixLeft / fixRight semantics - PARTIALLY RESOLVED.
;;;    A real fixed-cantilever export from Beam 4 (50 kN point load,
;;;    6 m span, fixed left end, NO support blocks placed at all)
;;;    came back with "supports": [] (completely empty) and
;;;    fixLeft/fixRight IDENTICAL to a totally different beam (4 pin
;;;    supports, free overhangs, no fixity). Since the computed
;;;    result was unmistakably a rigid fixed-end cantilever
;;;    (M = P*L exactly) while fixLeft/fixRight never changed, the
;;;    real mechanism appears to be: Beam 4 auto-treats an EMPTY
;;;    supports[] array as "fixed at the left end" so a blank beam
;;;    is never an unsolvable mechanism. fixLeft/fixRight may be
;;;    inert/legacy fields, or may only matter in combination with
;;;    other supports - untested.
;;;    Current script behavior (CORRECTED 2026-08-03 - see below):
;;;      - Fixed Support alone at the LEFT end, with NO Pin
;;;        Supports anywhere else -> writes "supports": [] and
;;;        leaves fixLeft/fixRight at Beam 4's own defaults. This
;;;        reproduces the confirmed-working case exactly.
;;;      - Anything else involving a Fixed Support (right end only,
;;;        or fixed end + pin supports elsewhere, or mid-span) falls
;;;        back to the OLD, still-unverified guess (fixLeft/fixRight
;;;        mode=1/active=true) and prints a warning. TO CONFIRM: in
;;;        Beam 4, build a beam with a fixed left end AND at least
;;;        one pin support elsewhere (using the Beam menu's fix-end
;;;        toggle, not just an empty support list), save, and send
;;;        it over - and separately, do the same for a fixed RIGHT
;;;        end on an otherwise-empty beam.
;;;    BUG FOUND & FIXED: this script used to write
;;;    fixLeft:{mode:0,active:true} as a blanket default on EVERY
;;;    file (copying BEAM_SAMPLE.bm4's template values), on the
;;;    assumption that value was inert. It isn't - it only looked
;;;    harmless in the one sample we tested because that beam had a
;;;    500mm overhang before its first support. A beam whose first
;;;    Pin Support sits right at X=0 (no overhang - the normal case)
;;;    picked up a small spurious fixed-end moment and a "fixed"
;;;    icon instead of a plain pin, with no Fixed Support block
;;;    involved at all. Fixed: the default is now fully OFF
;;;    (mode:1/active:false, same as fixRight's own default) unless
;;;    this script deliberately turns it on for the confirmed
;;;    empty-supports-cantilever case above.
;;;
;;; 6. dims[] - this looks like pure UI/canvas layout data (pixel
;;;    hit-zones etc.), not beam physics, so this script writes an
;;;    empty array and assumes Beam 4 regenerates it on open. If
;;;    Beam 4 refuses to open a file with empty dims[], that's the
;;;    first thing to report back.
;;; ============================================================

(vl-load-com)

;; ---- EDIT: auto-launch Beam 4 after writing the file ----------
;; Leave both nil for now (per your request, we'll wire this up
;; once we know Beam 4's install type - plain EXE vs MSIX/Store).
;; Beam 4 is a ClickOnce app (installed under
;; %LOCALAPPDATA%\Apps\2.0\...\Beam4.exe) - that path includes a
;; version-hash folder that changes on every auto-update, so we
;; launch via the ".bm4" file association (confirmed working)
;; instead of a hardcoded exe path. Only set *BM4-EXE-PATH* if you
;; want to bypass the file association and force a specific exe.
(setq *BM4-EXE-PATH* nil)   ; e.g. "C:\\Users\\...\\Beam4.exe"
;; ---------------------------------------------------------------

;; ---- Placeholders for data Beam 4 needs that the Dummy block
;; does not provide (see assumption #1 and #2 above). ------------
(setq *BM4-DEFAULT-GA* 0.0)     ; kN - written when no GA data exists at all (see header note)
(setq *BM4-DEFAULT-SWEIGHT* 0.0)     ; kN/m
(setq *BM4-MINSPACING* 60.0)         ; matches Beam 4's own default (see sample file)
(setq *BM4-END-TOL* 1.0)             ; mm - snap tolerance for "is this Fixed Support at a beam end?"
;; ---------------------------------------------------------------

;; ---- FALLBACK ONLY: used if a load block has no "Length" dynamic
;; property (shouldn't normally trigger).
(setq *TRI-LOAD-BASE-WIDTH* 44.0)
(setq *UNI-LOAD-BASE-WIDTH* 250.0)
;; ---------------------------------------------------------------

;; ---------- generic helpers (shared logic with DSN.lsp) ----------

(defun dsn-r (val)
  (rtos val 2 4)
)

(defun dsn-getnum (fullstr key / p)
  (setq p (vl-string-search (strcat key "=") fullstr))
  (if p
    (atof (substr fullstr (+ p (strlen key) 2)))
    nil
  )
)

(defun dsn-effname (en ed / obj nm)
  (setq nm (cdr (assoc 2 ed)))
  (setq obj (vlax-ename->vla-object en))
  (if (vl-catch-all-error-p
        (vl-catch-all-apply '(lambda () (setq nm (vla-get-EffectiveName obj)))))
    (cdr (assoc 2 ed))
    nm
  )
)

(defun dsn-attval (en ed tag / enatt edatt result)
  (setq result nil)
  (if (= (cdr (assoc 66 ed)) 1)
    (progn
      (setq enatt (entnext en))
      (setq edatt (if enatt (entget enatt) nil))
      (while (and edatt (= (cdr (assoc 0 edatt)) "ATTRIB"))
        (if (= (strcase (vl-string-trim " " (cdr (assoc 2 edatt)))) (strcase tag))
          (setq result (cdr (assoc 1 edatt)))
        )
        (setq enatt (entnext enatt))
        (setq edatt (if enatt (entget enatt) nil))
      )
    )
  )
  result
)

(defun dsn-today ( / d)
  (setq d (menucmd "M=$(edtime,$(getvar,date),YYYY-MO-DD)"))
  (if (and d (= (strlen d) 10))
    d
    (progn
      (setq d (rtos (getvar "CDATE") 2 6))
      (strcat (substr d 1 4) "-" (substr d 5 2) "-" (substr d 7 2))
    )
  )
)

(defun dsn-now-time ( / d)
  (setq d (menucmd "M=$(edtime,$(getvar,date),HH-MM-SS)"))
  (if (and d (= (strlen d) 8))
    d
    (progn
      (setq d (rtos (getvar "CDATE") 2 6))
      (strcat (substr d 10 2) "-" (substr d 12 2) "-" (substr d 14 2))
    )
  )
)

(defun dsn-sanitize (s / out i ch bad)
  (setq bad "\\/:*?\"<>|")
  (setq out "")
  (setq i 1)
  (while (<= i (strlen s))
    (setq ch (substr s i 1))
    (if (vl-string-search ch bad)
      (setq out (strcat out "_"))
      (setq out (strcat out ch))
    )
    (setq i (1+ i))
  )
  (vl-string-trim " " out)
)

(defun dsn-dynprop (en pname / obj dynProps p result rawval)
  (setq result nil)
  (setq obj (vlax-ename->vla-object en))
  (vl-catch-all-apply
    '(lambda ()
       (if (= (vla-get-IsDynamicBlock obj) :vlax-true)
         (progn
           (setq dynProps (vlax-invoke obj 'GetDynamicBlockProperties))
           (foreach p dynProps
             (if (and (not result)
                      (= (strcase (vla-get-PropertyName p)) (strcase pname)))
               (progn
                 (setq rawval (vla-get-Value p))
                 (setq result
                   (vl-catch-all-apply 'vlax-variant-value (list rawval)))
                 (if (vl-catch-all-error-p result) (setq result rawval))
               )
             )
           )
         )
       )
    ))
  result
)

(defun dsn-locked-p (path / f locked)
  (setq locked nil)
  (setq f (vl-catch-all-apply 'open (list path "a")))
  (if (or (vl-catch-all-error-p f) (not f))
    (setq locked T)
    (close f)
  )
  locked
)

(defun bm4-suffix-path (basepath n / ext base)
  (setq ext ".bm4")
  (setq base (substr basepath 1 (- (strlen basepath) (strlen ext))))
  (strcat base "_" (itoa n) ext)
)

(defun dsn-unique-path (basepath / path n)
  (setq path basepath)
  (setq n 2)
  (while (and (findfile path) (dsn-locked-p path))
    (setq path (bm4-suffix-path basepath n))
    (setq n (1+ n))
  )
  path
)

;; ---------- JSON helpers ----------

;; Escape backslashes and double-quotes for a JSON string value.
(defun bm4-esc (s / out i ch)
  (setq out "")
  (setq i 1)
  (while (<= i (strlen s))
    (setq ch (substr s i 1))
    (cond
      ((= ch "\\") (setq out (strcat out "\\\\")))
      ((= ch "\"") (setq out (strcat out "\\\"")))
      (t (setq out (strcat out ch)))
    )
    (setq i (1+ i))
  )
  out
)

(defun bm4-jstr (s) (strcat "\"" (bm4-esc s) "\""))
(defun bm4-num (v) (dsn-r v))
(defun bm4-bool (v) (if v "true" "false"))

;; Join a list of strings with a separator (no trailing separator).
(defun bm4-join (lst sep / s first x)
  (setq s "")
  (setq first T)
  (foreach x lst
    (setq s (strcat s (if first "" sep) x))
    (setq first nil)
  )
  s
)

;; (No MSIX/AUMID launcher needed - Beam 4 turned out to be a
;; ClickOnce app, not MSIX like DSNWinbeam was, so plain ShellExecute
;; via the .bm4 file association is enough. See the auto-open cond
;; near the bottom of c:BM4.)

;; ---------- main command ----------

(defun c:BM4 ( / ss i en ed effname layer
                beamE beamI beamEI beamEIExplicit beamGA hasGA beamFound dd
                dummyInsX beamLenMM lenParam
                supList loadList fixList
                fixLeftActive fixLeftMode fixRightActive fixRightMode
                minX maxX x xs xe q qmax insX
                path f sortedSups
                ptx ptv ptLoadList pl xscaleVal xEndCalc flipState isIncreasing flipKnown signedLen
                beamName fname sxv ldv
                supStrs tloadStrs ploadStrs jsonStr folderPath baseName )

  (prompt "\n=== BM4: Select the Dummy block, Pin/Fixed Support blocks, and LOAD blocks ===")
  (setq ss (ssget))

  (if (not ss)
    (progn (prompt "\nNo blocks selected.") (princ))
    (progn
      (setq supList nil)     ; list of X (world units, mm) - Pin Support
      (setq fixList nil)     ; list of X (world units, mm) - Fixed Support
      (setq loadList nil)    ; list of (type xstart xend val1 val2)
      (setq ptLoadList nil)  ; list of (x val)
      (setq beamFound nil)
      (setq dummyInsX nil beamLenMM nil beamName nil)
      (setq minX nil maxX nil)
      (setq fixLeftActive nil  fixLeftMode 1)   ; safe default: NOT fixed
      (setq fixRightActive nil fixRightMode 1)  ; safe default: NOT fixed
      ;; NOTE: fixLeftActive/Mode are only ever flipped to T/0 inside
      ;; the confirmed empty-supports-cantilever special case below,
      ;; or to T/1 (unverified guess) when a Fixed Support block is
      ;; explicitly present. A beam with ONLY Pin Supports - even one
      ;; sitting exactly at X=0 with zero overhang - now correctly
      ;; stays fully unfixed at both ends.

      (setq i 0)
      (repeat (sslength ss)
        (setq en (ssname ss i))
        (setq ed (entget en))

        (setq effname (if (= (cdr (assoc 0 ed)) "INSERT")
                         (strcase (dsn-effname en ed))
                         ""))
        (setq layer (if (assoc 8 ed) (strcase (cdr (assoc 8 ed))) ""))

        (cond

          ;; ---- non-block entity: ignore ----
          ((/= (cdr (assoc 0 ed)) "INSERT") nil)

          ;; ---- BEAM SECTION PROPERTIES ----
          ((wcmatch effname "*DUMMY*")
           (setq dd (dsn-attval en ed "DUMMY_DEF"))
           (setq hasGA nil)
           (if dd
             (progn
               (setq beamE (dsn-getnum dd "PE"))
               (setq beamI (dsn-getnum dd "PI"))
               ;; fallback: some Dummy blocks may list plain "E="/"I="
               ;; instead of the PERI catalog-style "PE="/"PI=" keys
               (if (not beamE) (setq beamE (dsn-getnum dd "E")))
               (if (not beamI) (setq beamI (dsn-getnum dd "I")))
               ;; Optional direct overrides, for sections (e.g. engineered
               ;; timber/LVL) whose catalog already lists bending/shear
               ;; stiffness directly instead of raw E and I. If present,
               ;; these are trusted straight over the PE/PI-derived values.
               ;; Add "\EI=xxx kNm2" and/or "\GA=xxx kN" to DUMMY_DEF to
               ;; use this - units are Beam 4 native (kN.m^2 / kN), NOT
               ;; the PE/PI units above.
               (setq beamEIExplicit (dsn-getnum dd "EI"))
               (setq beamGA (dsn-getnum dd "GA"))
               (if beamGA (setq hasGA T))
               (setq beamFound T)
               (setq beamName
                 (vl-string-trim " "
                   (substr dd 1 (if (vl-string-search "\\" dd) (vl-string-search "\\" dd) (strlen dd)))))
             )
             (progn
               (prompt "\nWARNING: Dummy block has no DUMMY_DEF attribute - using E=1, I=1 (EI will be meaningless).")
               (setq beamFound T)
             )
           )
           (if (not beamE)
             (progn (prompt "\nWARNING: No E value found - defaulting E=1.") (setq beamE 1.0)))
           (if (not beamI)
             (progn (prompt "\nWARNING: No I value found - defaulting I=1.") (setq beamI 1.0)))
           (setq dummyInsX (car (cdr (assoc 10 ed))))
           (setq lenParam (dsn-dynprop en "Abstand"))
           (if (and lenParam (numberp lenParam)) (setq beamLenMM lenParam))
          )

          ;; ---- TRIANGULAR LOAD ----
          ((wcmatch effname "*TRIANGULARLOAD*")
           (setq insX (car (cdr (assoc 10 ed))))
           (setq qmax (dsn-attval en ed "QMAX"))
           (setq qmax (if qmax (atof qmax) 0.0))
           (setq lenParam (dsn-dynprop en "Length"))
           (if (not (and lenParam (numberp lenParam)))
             (progn
               (prompt "\nWARNING: TriangularLoad has no 'Length' dynamic property - using fallback estimate.")
               (setq xscaleVal (if (assoc 41 ed) (cdr (assoc 41 ed)) 1.0))
               (setq lenParam (* xscaleVal *TRI-LOAD-BASE-WIDTH*))
             )
           )
           ;; The block's Flip parameter mirrors its geometry about a vertical line through
           ;; the insertion point itself, not just which end is tall, so "Flip state" (when
           ;; present) decides the signed length outright rather than trusting whatever
           ;; "Length" reports - toggling Flip does not reliably renegate "Length" the way
           ;; dragging the grip does. Its runtime value is normally a number (the state
           ;; index, 0 or 1), not the DXF state-label strings ("decreasing"/"increasing")
           ;; shown in the properties palette, but a literal string is also accepted in case
           ;; a given block/BricsCAD version returns one. A block instance predating the
           ;; property falls back to the Length-sign heuristic.
           (setq flipState (dsn-dynprop en "Flip state"))
           (setq flipKnown T)
           (cond
             ((= (type flipState) 'STR) (setq isIncreasing (= (strcase flipState) "INCREASING")))
             ((numberp flipState) (setq isIncreasing (/= flipState 0)))
             (T (setq flipKnown nil) (setq isIncreasing (< lenParam 0.0)))
           )
           (setq signedLen (if flipKnown (if isIncreasing (- (abs lenParam)) (abs lenParam)) lenParam))
           (setq xEndCalc (+ insX signedLen))
           (setq xs (min insX xEndCalc))
           (setq xe (max insX xEndCalc))
           (if isIncreasing
             (setq loadList (cons (list "TRI" xs xe 0.0 qmax) loadList))
             (setq loadList (cons (list "TRI" xs xe qmax 0.0) loadList))
           )
          )

          ;; ---- POINT LOAD ("Single Load", new naming - no direction
          ;; suffix. Legacy "*_SF_*" blocks are still supported below
          ;; as a fallback in case any old-style drawings turn up. ----
          ((= effname "SINGLE LOAD")
           (setq ptx (car (cdr (assoc 10 ed))))
           (setq ptv (dsn-attval en ed "VALUE"))
           (setq ptv (if ptv (atof ptv) 0.0))   ; passed through as-is: +down / -up
           (setq ptLoadList (cons (list ptx ptv) ptLoadList))
          )
          ((wcmatch effname "*_SF_*")   ; legacy fallback
           (setq ptx (car (cdr (assoc 10 ed))))
           (setq ptv (dsn-attval en ed "VALUE"))
           (setq ptv (if ptv (atof ptv) 0.0))
           (if (wcmatch effname "*_U*")
             (setq ptv (abs ptv))
             (setq ptv (- (abs ptv)))
           )
           (setq ptLoadList (cons (list ptx ptv) ptLoadList))
          )

          ;; ---- DISTRIBUTED (UNIFORM) LOAD ----
          ((wcmatch effname "*DISTRIBUTEDLOAD*")
           (setq insX (car (cdr (assoc 10 ed))))
           (setq lenParam (dsn-dynprop en "Length"))
           (if (and lenParam (numberp lenParam))
             (setq xEndCalc (+ insX lenParam))
             (progn
               (prompt "\nWARNING: DistributedLoad has no 'Length' dynamic property - using fallback estimate.")
               (setq xscaleVal (if (assoc 41 ed) (cdr (assoc 41 ed)) 1.0))
               (setq xEndCalc (+ insX (* xscaleVal *UNI-LOAD-BASE-WIDTH*)))
             )
           )
           (setq xs (min insX xEndCalc))
           (setq xe (max insX xEndCalc))
           (setq q (dsn-attval en ed "Q"))
           (setq q (if q (atof q) 0.0))
           (setq loadList (cons (list "UNI" xs xe q q) loadList))
          )

          ;; ---- PIN SUPPORT ----
          ((or (= effname "PIN SUPPORT") (= layer "PERISTATICS_BEARING") (wcmatch effname "RPB*"))
           (setq x (car (cdr (assoc 10 ed))))
           (setq supList (cons x supList))
          )

          ;; ---- FIXED SUPPORT (new) ----
          ((= effname "FIXED SUPPORT")
           (setq x (car (cdr (assoc 10 ed))))
           (setq fixList (cons x fixList))
          )

          (t
           (prompt (strcat "\nSkipped unrecognized block: " effname))
          )
        )
        (setq i (1+ i))
      )

      (if (not beamFound)
        (progn
          (prompt "\nWARNING: No beam (Dummy) block selected - using E=1, I=1 (EI will be meaningless).")
          (setq beamE 1.0)
          (setq beamI 1.0)
          (setq beamFound T)
        )
      )

      ;; ---- resolve beam extents ----
      (cond
        ((and dummyInsX beamLenMM)
         (setq minX dummyInsX)
         (setq maxX (+ dummyInsX beamLenMM))
        )
        (t
         (prompt "\nWARNING: Could not read Dummy block's 'Abstand' length property.")
         (prompt "\nFalling back to support/load extents (may be inaccurate for overhangs).")
         (setq minX nil maxX nil)
         (foreach sxv (append supList fixList)
           (if (or (not minX) (< sxv minX)) (setq minX sxv))
           (if (or (not maxX) (> sxv maxX)) (setq maxX sxv))
         )
         (foreach ldv loadList
           (if (or (not minX) (< (nth 1 ldv) minX)) (setq minX (nth 1 ldv)))
           (if (or (not maxX) (> (nth 2 ldv) maxX)) (setq maxX (nth 2 ldv)))
         )
        )
      )

      ;; ---- validation ----
      (cond
        ((and (not supList) (not fixList))
         (prompt "\nERROR: No support blocks found in selection. Aborting."))
        ((not minX)
         (prompt "\nERROR: Could not determine beam extents. Aborting."))
        (t
         (progn
           ;; ---- classify Fixed Support blocks: left end / right end / mid-span ----
           (cond
             ;; CONFIRMED case: exactly one Fixed Support, at the LEFT
             ;; end, and no Pin Supports at all -> Beam 4 treats an
             ;; empty supports[] array as a left-fixed cantilever, so
             ;; just leave supports empty and don't touch fixLeft/
             ;; fixRight. (Verified against a real Beam 4 export.)
             ((and (= (length fixList) 1) (not supList)
                   (<= (abs (- (car fixList) minX)) *BM4-END-TOL*))
              (setq fixLeftActive T) (setq fixLeftMode 0)
              (prompt "\nFixed left end, no other supports: using Beam 4's confirmed empty-supports cantilever behavior.")
             )
             (t
              (foreach fx fixList
                (cond
                  ((<= (abs (- fx minX)) *BM4-END-TOL*)
                   (prompt "\nNOTE: Fixed left end + other supports is UNTESTED in Beam 4 - using unverified guess (fixLeft mode=1/active=true). Please double-check the result.")
                   (setq fixLeftActive T) (setq fixLeftMode 1))
                  ((<= (abs (- fx maxX)) *BM4-END-TOL*)
                   (prompt "\nNOTE: Fixed right end is UNTESTED in Beam 4 - using unverified guess (fixRight mode=1/active=true). Please double-check the result.")
                   (setq fixRightActive T) (setq fixRightMode 1))
                  (t
                   (prompt "\nWARNING: Fixed Support found mid-span - Beam 4's format has no mid-span fixity. Added as a plain pin support instead (moment restraint is lost).")
                   (setq supList (cons fx supList))
                  )
                )
              )
             )
           )

           ;; ---- EI (kN.m^2): prefer an explicit "EI=" token from
           ;; DUMMY_DEF if present, otherwise derive from PE (N/mm^2)
           ;; and PI (cm^4): EI[kN.m^2] = PE[N/mm^2] * PI[cm^4] * 1e-5
           (if beamEIExplicit
             (setq beamEI beamEIExplicit)
             (setq beamEI (* beamE beamI 0.00001))
           )

           ;; ---- GA (kN): only comes from an explicit "GA=" token in
           ;; DUMMY_DEF (see hasGA). No such data exists in the raw
           ;; PA/PE/PI/PW fields, so there is nothing to derive it
           ;; from. See KNOWN-UNVERIFIED ASSUMPTION #1 at the top of
           ;; this file re: the GA checkbox in Beam 4's Section
           ;; Properties panel - once that's confirmed this fallback
           ;; goes away.
           (if (not hasGA)
             (prompt "\nNOTE: No GA (shear stiffness) data available for this section - writing GA=0.0 (no fabricated placeholder). Add \"\\GA=<value>\" to DUMMY_DEF if you have a real value, or set it manually in Beam 4's Section Properties.")
           )

           ;; ---- sort supports ascending ----
           (setq sortedSups (vl-sort supList '<))

           ;; ---- auto-build filename: "<beam name>_<date>_<time>.bm4" ----
           (setq baseName (dsn-sanitize (if beamName beamName "Beam")))
           (setq fname (strcat baseName "_" (dsn-today) "_" (dsn-now-time) ".bm4"))
           ;; All BM4 output goes into a "Beam4 Calculations" subfolder
           ;; next to the DWG - created once, then reused on every
           ;; later run (same DWG -> same folder every time).
           (setq folderPath (strcat (getvar "DWGPREFIX") "Beam4 Calculations\\"))
           (if (not (vl-file-directory-p folderPath))
             (progn
               (vl-mkdir folderPath)
               (prompt (strcat "\nCreated folder: " folderPath))
             )
           )
           (setq path (strcat folderPath fname))
           (setq path (dsn-unique-path path))
           (if (/= path (strcat folderPath fname))
             (prompt (strcat "\nNote: original filename was locked - using: " path))
           )

           ;; ---- build JSON array fragments ----
           (setq supStrs
             (mapcar
               '(lambda (sx)
                  (strcat "    {\n"
                          "      \"position\": " (bm4-num (- sx minX)) ",\n"
                          "      \"stiffness\": 0.0\n"
                          "    }"))
               sortedSups))

           (setq tloadStrs
             (mapcar
               '(lambda (ld)
                  (strcat "    {\n"
                          "      \"startPosition\": " (bm4-num (- (nth 1 ld) minX)) ",\n"
                          "      \"endPosition\": " (bm4-num (- (nth 2 ld) minX)) ",\n"
                          "      \"startLoad\": " (bm4-num (nth 3 ld)) ",\n"
                          "      \"endLoad\": " (bm4-num (nth 4 ld)) "\n"
                          "    }"))
               (reverse loadList)))

           (setq ploadStrs
             (mapcar
               '(lambda (pl)
                  (strcat "    {\n"
                          "      \"position\": " (bm4-num (- (car pl) minX)) ",\n"
                          "      \"load\": " (bm4-num (cadr pl)) "\n"
                          "    }"))
               (reverse ptLoadList)))

           ;; ---- assemble full .bm4 JSON ----
           (setq jsonStr
             (strcat
               "{\n"
               "  \"islocked\": false,\n"
               "  \"file\": {\n"
               "    \"folder\": " (bm4-jstr (substr folderPath 1 (max 0 (1- (strlen folderPath))))) ",\n"
               "    \"name\": " (bm4-jstr baseName) ",\n"
               "    \"extension\": \".bm4\",\n"
               "    \"Exists\": true,\n"
               "    \"Path\": " (bm4-jstr path) "\n"
               "  },\n"
               "  \"customer\": {\n"
               "    \"customerName\": \"\",\n"
               "    \"projectName\": \"\",\n"
               "    \"structureName\": \"\",\n"
               "    \"jobNo\": \"\",\n"
               "    \"versionName\": \"\",\n"
               "    \"date\": \"\",\n"
               "    \"drawing\": \"\",\n"
               "    \"sheet\": \"\",\n"
               "    \"totalsheets\": \"\",\n"
               "    \"rev\": null,\n"
               "    \"by\": null,\n"
               "    \"approved\": null\n"
               "  },\n"
               "  \"fixLeft\": {\n"
               "    \"mode\": " (itoa fixLeftMode) ",\n"
               "    \"active\": " (bm4-bool fixLeftActive) "\n"
               "  },\n"
               "  \"fixRight\": {\n"
               "    \"mode\": " (itoa fixRightMode) ",\n"
               "    \"active\": " (bm4-bool fixRightActive) "\n"
               "  },\n"
               "  \"symmetry\": {\n"
               "    \"mode\": 2,\n"
               "    \"active\": false\n"
               "  },\n"
               "  \"span\": {\n"
               "    \"Length\": " (bm4-num (- maxX minX)) ",\n"
               "    \"minspacing\": " (bm4-num *BM4-MINSPACING*) "\n"
               "  },\n"
               "  \"spec\": {\n"
               "    \"Name\": " (bm4-jstr (if beamName beamName "Beam")) ",\n"
               "    \"EI\": " (bm4-num beamEI) ",\n"
               "    \"GA\": " (bm4-num (if hasGA beamGA *BM4-DEFAULT-GA*)) ",\n"
               "    \"SWeight\": " (bm4-num *BM4-DEFAULT-SWEIGHT*) ",\n"
               "    \"libraryname\": \"Saved with File\"\n"
               "  },\n"
               "  \"supports\": [\n"
               (bm4-join supStrs ",\n")
               "\n  ],\n"
               "  \"udl\": {\n"
               "    \"load\": 0.0\n"
               "  },\n"
               "  \"ploads\": [\n"
               (bm4-join ploadStrs ",\n")
               "\n  ],\n"
               "  \"tloads\": [\n"
               (bm4-join tloadStrs ",\n")
               "\n  ],\n"
               "  \"spotvalues\": [],\n"
               "  \"dims\": [],\n"
               "  \"loadfactor\": {\n"
               "    \"value\": 1.0\n"
               "  }\n"
               "}\n"
             ))

           (setq f (open path "w"))
           (write-line jsonStr f)
           (close f)
           (prompt (strcat "\nWritten: " path))

           (if (> (+ (length fixList)) 0)
             (prompt "\nNOTE: fixLeft/fixRight mode values are an unverified guess - see the comment block at the top of BM4.lsp. Please sanity-check the fixity in Beam 4 before trusting results.")
           )
           (prompt "\nNOTE: GA and SWeight are placeholders (no source data in DUMMY_DEF) - review in Beam 4.")

           ;; ---- auto-open Beam 4 with the new file ----
           (prompt "\nOpening in Beam 4...")
           (cond
             ;; Manual override, only if *BM4-EXE-PATH* is explicitly set.
             (*BM4-EXE-PATH*
              (if (vl-catch-all-error-p
                    (vl-catch-all-apply
                      '(lambda ()
                         (startapp (strcat "\"" *BM4-EXE-PATH* "\" \"" path "\"")))))
                (prompt (strcat "\nCould not launch via *BM4-EXE-PATH* - open manually: " path))
              )
             )
             ;; Default (confirmed working): ShellExecute via the
             ;; ".bm4" file association - stays correct across Beam 4
             ;; ClickOnce auto-updates since it never hardcodes the
             ;; install path.
             (t
              (if (vl-catch-all-error-p
                    (vl-catch-all-apply
                      '(lambda ()
                         (startapp "cmd" (strcat "/c start \"\" \"" path "\"")))))
                (prompt (strcat "\nCould not auto-open - open Beam 4 and load: " path))
              )
             )
           )
         )
        )
      )
    )
  )
  (princ)
)

(prompt "\nBM4 loaded. Type BM4 to run.")
(princ)