// P0-Final (FC-06): auto-submit the magic-login form shortly after the page renders.
// Lives in an external file (instead of an inline <script>) so the Content Security
// Policy no longer needs broad inline-script allowances for this flow.
(function () {
    setTimeout(function () {
        var form = document.getElementById('magic-login-auto-form');
        if (form) { form.submit(); }
    }, 300);
})();
