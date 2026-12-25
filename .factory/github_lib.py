# Generated from `tl-product-ideas` (.factory/github_lib.py), do not edit here.
"""The only place where the factory talks to GitHub. Every answer is kept for the length of one command.

A question that GitHub does not answer raises GitHubError: the caller shows "unknown", never a guess.
Until C3.7 the commands act with the login of `gh`; the app's token then comes in here.
"""
import base64
import functools
import json
import os
import re
import shutil
import subprocess

ORG = "TrislabCompany"
STEP_LINE = re.compile(r"^Step: (\d+\.\d+\.\d+)( final)?[ \t]*\r?$", re.M)
VERSION = re.compile(r"^(?:(?P<component>[\w.-]+)/)?v(?P<version>\d+\.\d+\.\d+)$")  # a pre-release does not count

PULLS = """query($owner:String!,$repo:String!,$state:PullRequestState!,$after:String){
repository(owner:$owner,name:$repo){pullRequests(states:[$state],first:100,after:$after){
pageInfo{hasNextPage endCursor} nodes{number url title body isDraft headRefName headRefOid}}}}"""
OPEN = """query($owner:String!,$repo:String!,$after:String){
repository(owner:$owner,name:$repo){pullRequests(states:[OPEN],first:100,after:$after){
pageInfo{hasNextPage endCursor} nodes{id number url title isDraft createdAt author{login __typename}
reviewRequests(first:100){nodes{asCodeOwner}} autoMergeRequest{enabledAt}}}}}"""
LABELLED = """query($q:String!,$after:String){search(query:$q,type:ISSUE,first:100,after:$after){
issueCount pageInfo{hasNextPage endCursor} nodes{... on Issue{number title body url createdAt repository{name}
labels(first:50){nodes{name}}}}}}"""
FAILURES = """query($owner:String!,$repo:String!,$number:Int!){repository(owner:$owner,name:$repo){pullRequest(number:$number){
commits(last:50){nodes{commit{oid statusCheckRollup{contexts(first:100){nodes{
... on CheckRun{name conclusion completedAt} ... on StatusContext{context state createdAt}}}}}}}
timelineItems(last:50,itemTypes:[REMOVED_FROM_MERGE_QUEUE_EVENT]){nodes{
... on RemovedFromMergeQueueEvent{createdAt reason beforeCommit{statusCheckRollup{contexts(first:100){nodes{
... on CheckRun{name conclusion} ... on StatusContext{context state}}}}}}}}}}}"""
CHECKS = """query($owner:String!,$repo:String!,$sha:String!,$after:String){repository(owner:$owner,name:$repo){
object(expression:$sha){... on Commit{statusCheckRollup{contexts(first:100,after:$after){
pageInfo{hasNextPage endCursor} nodes{... on CheckRun{name conclusion startedAt checkSuite{workflowRun{workflow{name}}}}
... on StatusContext{context state createdAt}}}}}}}}"""
OFF = "mutation($id:ID!){disablePullRequestAutoMerge(input:{pullRequestId:$id}){pullRequest{number}}}"
GREEN = {"SUCCESS", "NEUTRAL", "SKIPPED"}
RED = {"FAILURE", "ERROR", "TIMED_OUT", "STARTUP_FAILURE"}  # a cancelled run says nothing about the change


class GitHubError(RuntimeError):
    pass


class NotFound(GitHubError):
    pass


def _gh(*args, token=None):
    exe = shutil.which("gh")
    if not exe:
        raise GitHubError("gh is not installed")
    env = dict(os.environ, GH_TOKEN=token) if token else None
    try:
        r = subprocess.run([exe, *args], capture_output=True, text=True, encoding="utf-8", timeout=60, env=env)
    except subprocess.TimeoutExpired:
        raise GitHubError("GitHub did not answer in 60 seconds") from None
    if r.returncode:
        text = " ".join(r.stderr.split())[:200]
        raise (NotFound if "HTTP 404" in text else GitHubError)(text or "gh failed")
    if not r.stdout.strip():
        return None  # GitHub answers some changes with nothing
    try:
        return json.loads(r.stdout)
    except ValueError:
        raise GitHubError("gh gave no JSON") from None


RESULT = re.compile(r"Passed!|Failed!|Total tests|^\s*(Passed|Failed|Skipped|Total):|\[FAIL\]|^\s*Failed \S+|Test Run|passed|failed", re.I)


def result_lines(log, limit=30):
    """The lines of an acceptance job's log that say how the tests went: counts and failing tests, without timestamps."""
    out = []
    for line in log.splitlines():
        line = re.sub(r"\x1b\[[0-9;]*[A-Za-z]", "", line)
        line = re.sub(r"^\d{4}-\d\d-\d\dT[\d:.]+Z ", "", line).strip()
        if line and RESULT.search(line) and line not in out:
            out.append(line[:200])
    return out[-limit:]


def step_of(pull):
    """(step, final, problem) of a pull request: its `Step:` line and its branch have to agree."""
    m, branch = STEP_LINE.search(pull["body"] or ""), pull["branch"]
    if not m:
        return None, False, None
    if not branch.startswith(m.group(1) + "-"):
        return None, False, f"#{pull['number']} says Step: {m.group(1)}, but its branch is {branch}: it is not counted"
    return m.group(1), bool(m.group(2)), None


class GitHub:
    def __init__(self, gh=_gh, app=None, git_options=()):
        """`app(repo)` gives a token of the factory app: with it, pull requests, tags and issues are opened by the app
        and not by the person. `git_options` does the same for a push that is made without a worktree."""
        self._gh, self._app, self.git_options = gh, app, git_options

    def _as_app(self, repo, *args):
        token = self._app(repo) if self._app else None
        return self._gh(*args, token=token) if token else self._gh(*args)

    def create_draft(self, repo, branch, title, body):
        """Opens a draft pull request to main and returns its address."""
        return self.create_pull(repo, branch, title, body, draft=True)

    def create_pull(self, repo, branch, title, body, draft):
        return self._as_app(repo, "api", f"repos/{ORG}/{repo}/pulls", "-f", f"title={title}", "-f", f"head={branch}", "-f",
                        "base=main", "-f", f"body={body}", "-F", f"draft={'true' if draft else 'false'}")["html_url"]

    @functools.lru_cache(maxsize=None)
    def pulls(self, repo):
        """The open and merged pull requests; a closed one that did not merge is no state of a step."""
        out = []
        for state in ("OPEN", "MERGED"):
            for page in self._pages(PULLS, lambda d: d["repository"]["pullRequests"], owner=ORG, repo=repo, state=state):
                out += [{"number": n["number"], "url": n["url"], "title": n["title"], "body": n["body"],
                         "draft": n["isDraft"], "branch": n["headRefName"], "head": n["headRefOid"],
                         "merged": state == "MERGED"}
                        for n in page["nodes"]]
        return out

    def _pages(self, query, pick, **values):
        """Every page of a GraphQL list, which `pick` finds in the answer."""
        while True:
            fields = [x for k, v in values.items() for x in ("-f", f"{k}={v}")]
            page = pick(self._gh("api", "graphql", "-f", f"query={query}", *fields)["data"])
            yield page
            if not page["pageInfo"]["hasNextPage"]:
                return
            values["after"] = page["pageInfo"]["endCursor"]

    def pull(self, repo, number):
        """One pull request, with what `check` needs."""
        n = self._gh("api", f"repos/{ORG}/{repo}/pulls/{number}")
        return {"number": n["number"], "body": n["body"], "branch": n["head"]["ref"]}

    def open_pulls(self, repo):
        """The open pull requests, with what decides who merges them."""
        out = []
        for page in self._pages(OPEN, lambda d: d["repository"]["pullRequests"], owner=ORG, repo=repo):
            for n in page["nodes"]:
                who = n["author"] or {"login": "a deleted account", "__typename": ""}
                out.append({"id": n["id"], "number": n["number"], "url": n["url"], "title": n["title"],
                            "draft": n["isDraft"], "created": n["createdAt"],
                            "owner_review": any(x["asCodeOwner"] for x in n["reviewRequests"]["nodes"]),
                            "author": who["login"], "bot": who["__typename"] == "Bot", "auto": bool(n["autoMergeRequest"])})
        return out

    def org_repos(self):
        """The names of the organisation's repositories that are not archived."""
        out, page = [], 1
        while True:
            got = self._gh("api", f"orgs/{ORG}/repos?type=all&per_page=100&page={page}") or []
            out += [r["name"] for r in got if not r["archived"]]
            if len(got) < 100:
                return out
            page += 1

    def needs_human(self):
        """The open `needs-human` issues of every repository of the organisation."""
        return self._labelled("needs-human")

    @functools.lru_cache(maxsize=None)
    def requests(self):
        """The same of the `work-request` issues. Nobody outside the organisation can give an issue a label."""
        return self._labelled("work-request")

    def _labelled(self, label):
        out, count = [], 0
        for page in self._pages(LABELLED, lambda d: d["search"], q=f"org:{ORG} is:issue is:open label:{label}"):
            count = page["issueCount"]
            out += [{"repo": n["repository"]["name"], "number": n["number"], "title": n["title"], "body": n["body"],
                     "url": n["url"], "created": n["createdAt"], "labels": {x["name"] for x in n["labels"]["nodes"]}}
                    for n in page["nodes"]]
        if len(out) < count:
            raise GitHubError(f"GitHub gave {len(out)} of {count} issues")
        return out

    def failures(self, repo, number, ignore=()):
        """[{"time", "what"}] of one pull request, the oldest first: one for each commit with a red check or a red
        verifier, and one for each time the merge queue dropped it. `ignore` names checks that do not count: a drop for
        which only they were red does not count either, such as `merge-gate` while main is red."""
        pull = self._gh("api", "graphql", "-f", f"query={FAILURES}", "-f", f"owner={ORG}", "-f", f"repo={repo}", "-F",
                        f"number={number}")["data"]["repository"]["pullRequest"]
        def reds(commit):
            return [(c.get("completedAt") or c.get("createdAt") or "", c.get("name") or c.get("context") or "")
                    for c in ((commit or {}).get("statusCheckRollup") or {"contexts": {"nodes": []}})["contexts"]["nodes"]
                    if (c.get("conclusion") or c.get("state")) in RED]

        def counts(name):
            return name.split(" / ")[-1] not in ignore
        out = []
        for commit in (n["commit"] for n in pull["commits"]["nodes"]):
            red = [(time, name) for time, name in reds(commit) if counts(name)]
            if red:
                names = ", ".join(sorted({name for _, name in red}))
                out.append({"time": max(time for time, _ in red), "what": f"#{number} {commit['oid'][:7]} {names}"})
        for e in pull["timelineItems"]["nodes"]:
            reason, red = e["reason"] or "no reason given", [name for _, name in reds(e.get("beforeCommit"))]
            if "manual" not in reason.lower() and (not red or any(map(counts, red))):  # manual: a person took it out
                out.append({"time": e["createdAt"], "what": f"#{number} dropped by the merge queue ({reason})"})
        return sorted(out, key=lambda f: f["time"])

    def checks(self, repo, sha):
        """[(name, answer)] of every check on a commit; the answer is None while it runs. When a workflow ran a check more
        than once on the same commit, its latest run counts."""
        def pick(data):
            commit = data["repository"]["object"]
            if not commit:
                raise GitHubError(f"{repo} has no commit {sha}")
            return (commit["statusCheckRollup"] or {"contexts": {"nodes": [], "pageInfo": {"hasNextPage": False}}})["contexts"]
        latest = {}
        for c in (c for page in self._pages(CHECKS, pick, owner=ORG, repo=repo, sha=sha) for c in page["nodes"]):
            name = c.get("name") or c.get("context")
            run = (c.get("checkSuite") or {}).get("workflowRun")
            answer = None if c.get("state") in ("PENDING", "EXPECTED") else c.get("conclusion") or c.get("state")
            key, time = (run and run["workflow"]["name"], name), c.get("startedAt") or c.get("createdAt") or "9"  # not begun
            if key not in latest or time >= latest[key][0]:
                latest[key] = time, name, answer
        return [(name, answer) for _, name, answer in latest.values()]

    def acceptance_output(self, repo, sha, name):
        """How the acceptance tests went on a commit, as the lines of the job's log that say so; a sentence that says why
        when they cannot be read, so the verifier is never given nothing without a reason."""
        try:
            runs = self._gh("api", f"repos/{ORG}/{repo}/commits/{sha}/check-runs?per_page=100")["check_runs"]
            mine = [r for r in runs if r["name"] == name or r["name"].startswith(name + " /")]
            if not mine:
                return f"no check named {name} on this commit"
            exe = shutil.which("gh")
            r = subprocess.run([exe, "api", "--allow-escape-sequences", f"repos/{ORG}/{repo}/actions/jobs/{mine[-1]['id']}/logs"], capture_output=True,
                               text=True, encoding="utf-8", timeout=120)
            if r.returncode:
                return "the log of the acceptance job cannot be read: " + " ".join(r.stderr.split())[:120]
            return "\n".join(result_lines(r.stdout)) or "the acceptance job's log has no test result"
        except (GitHubError, OSError, KeyError, TypeError, subprocess.TimeoutExpired) as e:
            return f"the acceptance output cannot be read: {type(e).__name__}"

    def head(self, repo):
        """The last commit of main."""
        return self._gh("api", f"repos/{ORG}/{repo}/commits/main")["sha"]

    def tag(self, repo, name):
        """The commit of a tag, or None when there is none."""
        try:
            got = self._gh("api", f"repos/{ORG}/{repo}/git/ref/tags/{name}")["object"]
        except NotFound:
            return None
        if got["type"] != "commit":
            raise GitHubError(f"the tag {name} of {repo} was not made by the factory")
        return got["sha"]

    def create_tag(self, repo, name, sha):
        try:
            self._as_app(repo, "api", f"repos/{ORG}/{repo}/git/refs", "-f", f"ref=refs/tags/{name}", "-f", f"sha={sha}")
        except GitHubError as e:
            if "rule" not in str(e).lower():
                raise
            raise GitHubError(f"a tag ruleset of {repo} keeps {name} from the factory app: an owner adds "
                              f"trislab-factory to the bypass list of its release-tag-creation ruleset ({e})") from None

    def create_release_tag(self, repo, name, sha):
        """An annotated tag, as release tags are."""
        made = self._as_app(repo, "api", f"repos/{ORG}/{repo}/git/tags", "-f", f"tag={name}", "-f",
                            f"message={name.replace('/', ' ')}", "-f", f"object={sha}", "-f", "type=commit")
        self.create_tag(repo, name, made["sha"])

    def commit_of(self, repo, ref):
        return self._gh("api", f"repos/{ORG}/{repo}/commits/{ref}")["sha"]

    def tag_names(self, repo):
        out, page = set(), 1
        while True:
            got = self._gh("api", f"repos/{ORG}/{repo}/tags?per_page=100&page={page}")
            out |= {t["name"] for t in got}
            if len(got) < 100:
                return out
            page += 1

    def merged_checks(self, repo, sha):
        """[(name, conclusion)] of the pull request that was merged into main as the commit `sha`, or None."""
        pulls = self._gh("api", f"repos/{ORG}/{repo}/commits/{sha}/pulls")
        head = next((p["head"]["sha"] for p in pulls
                     if p["merged_at"] and p["base"]["ref"] == "main" and p["merge_commit_sha"] == sha), None)
        if not head:
            return None
        got = self._gh("api", f"repos/{ORG}/{repo}/commits/{head}/check-runs?per_page=100")
        if got["total_count"] > len(got["check_runs"]):
            raise GitHubError(f"{repo}: more than 100 checks on {head[:7]}")
        return [(c["name"], c["conclusion"] if c["status"] == "completed" else None) for c in got["check_runs"]]

    def close_issue(self, repo, number, body, labels):
        """Closes an issue with a new text and exactly these labels, in one change: it is never closed without them."""
        got = self._gh("api", "-X", "PATCH", f"repos/{ORG}/{repo}/issues/{number}", "-f", "state=closed", "-f",
                       f"body={body}", *(x for name in labels for x in ("-f", f"labels[]={name}")))
        if not set(labels) <= {x["name"] for x in got["labels"]}:
            raise GitHubError(f"{repo}#{number} is closed, but without the labels {', '.join(labels)}: add them by hand")

    def open_issue(self, repo, title, body, labels):
        """Opens an issue and returns its address. GitHub creates a label that is not there yet."""
        return self._as_app(repo, "api", f"repos/{ORG}/{repo}/issues", "-f", f"title={title}", "-f", f"body={body}",
                        *(x for name in labels for x in ("-f", f"labels[]={name}")))["html_url"]

    def set_variable(self, name, value, repo=None):
        """Changes a variable of the organisation, or of one repository. It has to exist."""
        owner = f"repos/{ORG}/{repo}" if repo else f"orgs/{ORG}"
        self._gh("api", "-X", "PATCH", f"{owner}/actions/variables/{name}", "-f", f"value={value}")

    def auto_merge_off(self, pull_id):
        self._gh("api", "graphql", "-f", f"query={OFF}", "-f", f"id={pull_id}")

    @functools.lru_cache(maxsize=None)
    def issues(self, repo, label):
        """Every issue with a label, open or closed."""
        limit = 500
        got = self._gh("issue", "list", "-R", f"{ORG}/{repo}", "--label", label, "--state", "all", "--limit",
                       str(limit), "--json", "number,title,body,state,labels,url,closedAt")
        if len(got) >= limit:
            raise GitHubError(f"{repo} has {limit} or more issues with the label {label}")
        return [{**i, "open": i["state"] == "OPEN", "labels": {x["name"] for x in i["labels"]}} for i in got]

    @functools.lru_cache(maxsize=None)
    def versions(self, repo):
        """{component or None: [released versions as number tuples]} from the repository's tags."""
        out, page = {}, 1
        while True:
            got = self._gh("api", f"repos/{ORG}/{repo}/tags?per_page=100&page={page}")
            for t in got:
                m = VERSION.match(t["name"])
                if m:
                    out.setdefault(m.group("component"), []).append(tuple(map(int, m.group("version").split("."))))
            if len(got) < 100:
                return out
            page += 1

    @functools.lru_cache(maxsize=None)
    def releases(self, name):
        """[(tag, the day it was published)] of any repository `owner/name`, without drafts and pre-releases."""
        out = []
        for page in range(1, 6):  # the newest 500 are enough
            got = self._gh("api", f"repos/{name}/releases?per_page=100&page={page}")
            out += [(r["tag_name"], r["published_at"][:10]) for r in got if not r["draft"] and not r["prerelease"]]
            if len(got) < 100:
                break
        return out

    def commit(self, name, tag):
        """The commit that a tag of any repository `owner/name` stands for."""
        return self._gh("api", f"repos/{name}/commits/{tag}")["sha"]

    @functools.lru_cache(maxsize=None)
    def file(self, repo, path):
        """The text of a file on main, or None when it is not there."""
        self._gh("api", f"repos/{ORG}/{repo}")  # a missing or hidden repository is an error, not a missing file
        try:
            got = self._gh("api", f"repos/{ORG}/{repo}/contents/{path}?ref=main")
        except NotFound:
            return None
        return base64.b64decode(got["content"]).decode("utf-8").replace("\r\n", "\n")

    def verify_pull(self, repo, number):
        """One pull request, with what `verify` needs. Never cached: the head commit moves."""
        n = self._gh("api", f"repos/{ORG}/{repo}/pulls/{number}")
        return {"number": n["number"], "id": n["node_id"], "head": n["head"]["sha"], "draft": n["draft"],
                "author": n["user"]["login"].removesuffix("[bot]"), "title": n["title"], "body": n["body"],
                "labels": [x["name"] for x in n["labels"]]}

    def pull_files(self, repo, number):
        """The paths that a pull request changes (also the old name of a renamed file)."""
        out, page = [], 1
        while True:
            got = self._gh("api", f"repos/{ORG}/{repo}/pulls/{number}/files?per_page=100&page={page}")
            for f in got:
                out += [f["filename"]] + ([f["previous_filename"]] if f.get("previous_filename") else [])
            if len(got) < 100:
                return out
            page += 1

    def pull_diff(self, repo, number):
        """The diff of a pull request, as text."""
        exe = shutil.which("gh")
        if not exe:
            raise GitHubError("gh is not installed")
        r = subprocess.run([exe, "pr", "diff", str(number), "-R", f"{ORG}/{repo}"], capture_output=True, text=True,
                           encoding="utf-8", timeout=120)
        if r.returncode:
            raise GitHubError(" ".join(r.stderr.split())[:200] or "gh failed")
        return r.stdout

    def product_ids(self):
        """The ids of every product and site, for the guard of a starter, from the catalogs of the headquarters."""
        import yaml
        ids = []
        for path, key in (("product-saas/catalog.yaml", "products"), ("product-website/catalog.yaml", "websites"),
                          ("product-webapp/catalog.yaml", "webapps")):
            text = self.file("tl-product-ideas", path)
            ids += [str(p["id"]) for p in (yaml.safe_load(text) or {}).get(key, [])] if text else []
        return ids

    def rulesets(self, repo):
        """[(id, name)] of the rulesets of a repository."""
        return [(r["id"], r["name"]) for r in self._gh("api", f"repos/{ORG}/{repo}/rulesets?per_page=100") or []]

    def delete_ruleset(self, repo, ruleset_id):
        self._gh("api", "-X", "DELETE", f"repos/{ORG}/{repo}/rulesets/{ruleset_id}")

    def behind(self, repo, head):
        """How many commits of main a pull request's head lacks."""
        return self._gh("api", f"repos/{ORG}/{repo}/compare/main...{head}")["behind_by"]

    def statuses(self, repo, sha):
        """[(context, state, who posted it)] of the commit statuses of a commit, the latest of each context."""
        got = self._gh("api", f"repos/{ORG}/{repo}/commits/{sha}/statuses?per_page=100") or []
        latest = {}
        for s in got:  # newest first
            latest.setdefault(s["context"], (s["context"], s["state"], (s.get("creator") or {}).get("login", "")))
        return list(latest.values())

    def merge(self, repo, number, sha):
        """Squash-merges a pull request, only when its head is still `sha`."""
        self._gh("api", "-X", "PUT", f"repos/{ORG}/{repo}/pulls/{number}/merge", "-f", "merge_method=squash", "-f", f"sha={sha}")

    def dispatch(self, repo, workflow):
        """Starts a workflow on main. GitHub starts none for a merge made with a workflow's own token."""
        self._gh("api", f"repos/{ORG}/{repo}/actions/workflows/{workflow}/dispatches", "-f", "ref=main")

    def variable(self, repo, name):
        """The value of a repository variable, or None."""
        try:
            return self._gh("api", f"repos/{ORG}/{repo}/actions/variables/{name}")["value"]
        except NotFound:
            return None
