using System;
using System.Globalization;
using System.Net;
using System.Text;

public static class Appendix
{


    const string Style =
        "body{font:10pt/1.4 'Segoe UI',Arial,sans-serif;color:#17283d;max-width:180mm;margin:24px auto;padding:0 16px}" +
        "h1{font-size:18pt;margin:0 0 4px}h2{font-size:12pt;margin:18px 0 4px;border-bottom:2px solid #17283d}" +
        "p{margin:4px 0}ul{margin:4px 0;padding-left:18px}" +
        "h1,h2,td,p{overflow-wrap:anywhere;word-wrap:break-word}" +
        "table{width:100%;border-collapse:collapse;margin:6px 0;font-size:9pt}" +
        "th,td{border:1px solid #b8c4d0;padding:4px 6px;text-align:left;vertical-align:top}th{background:#eef2f6}" +
        "code{font-family:Consolas,monospace;word-break:break-all}.note{white-space:pre-wrap}" +
        ".PASS{color:#00776e;font-weight:bold}.FAIL{color:#b22222;font-weight:bold}.INCONCLUSIVE{color:#8a6500;font-weight:bold}" +
        ".review td{height:28px}section{break-inside:avoid;page-break-inside:avoid}" +
        "@page{margin:14mm}@media print{body{margin:0;padding:0;max-width:none}h2{break-after:avoid;page-break-after:avoid}}";

    // runs[0] is the original run; later entries are further attempts, oldest first, in the order supplied.
    // names[i] is the source filename of runs[i].
    public static string Render(string project, string[] names, Run[] runs, string note, System.Collections.Generic.List<PreviousCriteria> history=null,string issues="",ReportProfile profile=null,bool brief=false,int open=0,ReviewProject tests=null)
    {
        if (names == null) throw new ArgumentNullException("names");
        if (runs == null) throw new ArgumentNullException("runs");
        if (runs.Length == 0 || names.Length != runs.Length)
            throw new ArgumentException("Supply at least one run and exactly one filename per run.");
        foreach (Run run in runs)
            if (run == null) throw new ArgumentException("Runs must not contain null.", "runs");

        var rule=runs[0].Rule;
        StringBuilder h = new StringBuilder();
        h.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\">")
         .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\">")
         .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
         .Append("<title>Evidence appendix - ").Append(E(project)).Append("</title><style>").Append(Style).Append("</style></head><body>\n");

        h.Append((profile??new ReportProfile()).Heading(brief)).Append("<p><b>Open or pending issues:</b> ").Append(open).Append("</p>")
         .Append("<p><b>Project:</b> ").Append(E(project)).Append("</p>")
         .Append("<p><b>Requirement revision:</b> ").Append(E(rule.Label())).Append(" &nbsp; <b>Human review:</b> PENDING</p>")
         .Append("<p>Verdicts are computed from the recorded samples. They are not an acceptance decision, sign-off or certification.</p>\n");
        if (!brief && !string.IsNullOrEmpty(note))
            h.Append("<h2>Note</h2><p class=\"note\">").Append(E(note)).Append("</p>\n");

        h.Append("<h2>Active criteria</h2><p> All limits are inclusive.</p><ul>")
         .Append("<li><b>Start permissive:</b> ").Append(E(rule.Sequence())).Append(".</li>")
         .Append("<li><b>Speed tracking:</b> measured speed enters target &plusmn;").Append(rule.Band).Append("% no later than ").Append(rule.Deadline).Append(" ms after the start edge ")
         .Append("and stays in that band for at least ").Append(rule.Dwell).Append(" ms of consecutive samples.</li>")
         .Append("<li><b>Sampling:</b> 100 ms period (time tolerance 0.000001 ms). Exactly one rising start edge; positive, constant target from that edge.</li>")
         .Append("<li><b>INCONCLUSIVE:</b> missing samples, a truncated recording or unknown event order prevent a PASS or FAIL.</li></ul>\n");

        if(!brief && history!=null && history.Count>0){
            h.Append("<h2>Superseded revisions</h2><p>Historical results only. The active criteria govern the following attempt summary.</p>");
            foreach(var prev in history){
                if(prev.When!=null)h.Append("<p>Change to revision ").Append(prev.Rule.Revision+1).Append(" &mdash; ").Append(E(prev.When+" / "+prev.Author+" / "+prev.Reason)).Append("</p>");
                h.Append("<p><b>").Append(E(prev.Rule.Label())).Append("</b> &mdash; ").Append(E(prev.Rule.Tracking())).Append(". ").Append(E(prev.Rule.Sequence())).Append(".</p><ul>");
                foreach(string result in prev.Results)h.Append("<li>").Append(E(result)).Append("</li>");
                h.Append("</ul>");
            }
        }
        h.Append("<h2>Attempt summary</h2><table><thead><tr><th>Attempt</th><th>File</th><th>Start permissive</th><th>Speed tracking</th></tr></thead><tbody>");
        for (int i = 0; i < runs.Length; i++)
        {
            h.Append("<tr><td>").Append(Label(i)).Append("</td><td>").Append(E(names[i])).Append("</td>");
            Verdict(h, runs[i].Sequence);
            Verdict(h, runs[i].Tracking);
            h.Append("</tr>");
        }
        h.Append("</tbody></table><p>Order is as supplied: original first, then later attempts chronologically. ")
         .Append("Recording dates are not verified.</p>\n");

        if(!brief)
        for (int i = 0; i < runs.Length; i++)
        {
            Run run = runs[i];
            h.Append("<section><h2>").Append(Label(i)).Append(": ").Append(E(names[i])).Append("</h2>")
             .Append("<p><b>SHA-256:</b> <code>").Append(E(run.Hash)).Append("</code></p>")
             .Append("<p><b>Samples:</b> ").Append(run.Samples.Count.ToString(CultureInfo.InvariantCulture))
             .Append(" &nbsp; <b>Start edge:</b> ").Append(StartEdge(run)).Append("</p>")
             .Append("<table><thead><tr><th>Check / finding</th><th>Verdict</th><th>Row</th><th>Time (ms)</th>")
             .Append("<th>Ready</th><th>Start</th><th>Target (rpm)</th><th>Measured (rpm)</th><th>Duty (%)</th></tr></thead><tbody>");
            Evidence(h, "Start permissive", run, run.Sequence);
            Evidence(h, "Speed tracking", run, run.Tracking);
            h.Append("</tbody></table>");
            if(run.Mapping!=null)h.Append("<p><b>Signal mapping:</b> ").Append(E(run.Mapping.Describe())).Append("</p>");
            h.Append("</section>\n");
        }

        if(!brief && tests!=null && tests.Executions.Count>0){
            h.Append("<h2>Test executions</h2><p>Operator names are self-reported. Independent review remains pending.</p>");
            foreach(var ex in tests.Executions){
                var plan=tests.Procedures[ex.Plan];
                var recordedRule=ex.CriteriaRevision==tests.Rule.Revision?tests.Rule:tests.History[ex.CriteriaRevision-1].Rule;
                h.Append("<h3>").Append(E(plan.ToString())).Append(" / ").Append(E(plan.Asset)).Append(" / ").Append(E(ex.Outcome())).Append("</h3>")
                 .Append("<p>").Append(E(ex.Operator)).Append(" / ").Append(E(ex.Time)).Append(" / ").Append(E(recordedRule.Label())).Append("</p>")
                 .Append("<p>Recording SHA-256 <code>").Append(E(ex.Hash)).Append("</code></p>")
                 .Append("<table><thead><tr><th>Instruction</th><th>Expected</th><th>Method</th><th>Result</th><th>Evidence</th><th>Comparison</th></tr></thead><tbody>");
                for(int i=0;i<plan.Steps.Count;i++){
                    var step=plan.Steps[i];
                    h.Append("<tr>");
                    foreach(var value in new[]{step.Instruction,step.Expected,step.Mode,ex.Results[i],ex.Details[i],tests.Comparison(ex,i)})
                        h.Append("<td>").Append(E(value)).Append("</td>");
                    h.Append("</tr>");
                }
                h.Append("</tbody></table>");
            }
        }
        if(!brief && !string.IsNullOrEmpty(issues))h.Append("<h2>Issue register</h2><p class=\"note\">").Append(E(issues)).Append("</p>");
        h.Append("<section><h2>Human review: PENDING</h2><p>To be completed by the reviewer.</p>")
         .Append("<table class=\"review\"><tbody><tr><th>Reviewer</th><td></td><th>Date</th><td></td></tr>")
         .Append("<tr><th>Decision and comments</th><td colspan=\"3\"></td></tr></tbody></table>")
         .Append("<p>Row numbers are 1-based source file lines (header is row 1). Each SHA-256 identifies the file bytes analyzed; ")
         .Append("it does not establish authorship.</p></section>\n</body></html>\n");
        return h.ToString();
    }

    static string Label(int i)
    {
        return i == 0 ? "Original" : "Attempt " + (i + 1).ToString(CultureInfo.InvariantCulture);
    }

    static string E(string text)
    {
        return WebUtility.HtmlEncode(text ?? "");
    }

    static string N(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    static void Verdict(StringBuilder h, Check check)
    {
        h.Append("<td class=\"").Append(E(check.Verdict)).Append("\">").Append(E(check.Verdict)).Append("</td>");
    }

    static void Evidence(StringBuilder h, string title, Run run, Check check)
    {
        Sample s = run.Samples[check.Index];
        h.Append("<tr><td><b>").Append(title).Append("</b><br>").Append(E(check.Reason)).Append("</td>");
        Verdict(h, check);
        h.Append("<td>").Append(s.Row.ToString(CultureInfo.InvariantCulture))
         .Append("</td><td>").Append(N(s.Time))
         .Append("</td><td>").Append(s.Ready ? "1" : "0")
         .Append("</td><td>").Append(s.Start ? "1" : "0")
         .Append("</td><td>").Append(N(s.Target))
         .Append("</td><td>").Append(N(s.Measured))
         .Append("</td><td>").Append(N(s.Duty)).Append("</td></tr>");
    }

    static string StartEdge(Run run)
    {
        for (int i = 1; i < run.Samples.Count; i++)
        {
            Sample s = run.Samples[i];
            if (s.Start && !run.Samples[i - 1].Start)
                return "row " + s.Row.ToString(CultureInfo.InvariantCulture) + ", " + N(s.Time) + " ms";
        }
        return "not found";
    }
}
