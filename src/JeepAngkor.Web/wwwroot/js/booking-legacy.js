// Moved unchanged from the inline date picker <script> of booking.aspx.
$(document).ready(function (e) {
    $('#arr-date').datetimepicker({
        lang: 'en',
        timepicker: false,
        mask: true,
        format: 'd/m/Y',
        //minDate: '-1970/01/01',//yesterday is minimum date(for today use 0 or -1970/01/01)
        maxDate: false,
        scrollMonth: false
    });
    $('#dep-date').datetimepicker({
        lang: 'en',
        timepicker: false,
        mask: true,
        format: 'd/m/Y',
        //minDate: '-1970/01/01',//yesterday is minimum date(for today use 0 or -1970/01/01)
        maxDate: false,
        scrollMonth: false
    });
});
