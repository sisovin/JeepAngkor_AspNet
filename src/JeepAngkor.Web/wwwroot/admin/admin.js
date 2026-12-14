// Admin behaviour without inline handlers (the CSP blocks those).
document.addEventListener('click', function (e) {
    // Back / Cancel buttons: <input type="button" data-href="/admin/...">
    var b = e.target.closest('input[data-href]');
    if (b) { window.location.href = b.getAttribute('data-href'); return; }

    // Narrow screens: open and close the side menu.
    if (e.target.closest('[data-toggle-nav]')) { document.body.classList.toggle('nav-open'); return; }
    if (document.body.classList.contains('nav-open') && !e.target.closest('#adm-side')) {
        document.body.classList.remove('nav-open');
    }
});

// Chosen image files are shown in the form's preview image before upload.
document.addEventListener('change', function (e) {
    var input = e.target;
    if (input.type !== 'file' || !input.files || !input.files[0]) return;
    var form = input.closest('form');
    var img = form && form.querySelector('img.media-preview, .photo-row img');
    if (img) { img.src = URL.createObjectURL(input.files[0]); }
});
