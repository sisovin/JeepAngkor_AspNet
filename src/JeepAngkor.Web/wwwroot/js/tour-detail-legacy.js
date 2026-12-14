// Moved unchanged from the inline <script> blocks of tour-detail.aspx (it does not use the master page,
// and its scroll handler differs from MasterPage.master: no background change).
document.documentElement.style.overflowX = 'hidden';

$(document).ready(function () {
    $('[data-toggle="tooltip"]').tooltip();
    $(".message_close").click(function () {
        $(".message_box").hide(450);
    });
    if ($(window).width() > 768) {
        $('ul.nav li.dropdown').hover(function () {
            $(this).find('.dropdown-menu').stop(true, true).delay(200).fadeIn(500);
        }, function () {
            $(this).find('.dropdown-menu').stop(true, true).delay(200).fadeOut(500);
        });
    }
    // end
});
$(window).scroll(function () {
    if (jQuery(window).width() > 1028) {
        var scroll = $(this).scrollTop();
        if (scroll >= 50) {
            $('.header_inner').css("position", "fixed");
            $('.header_inner').css("top", "0px");
            $('.header_inner').css("z-index", 9);
            $('.header_inner').addClass('animated fadeInDown');
        }
        else if (scroll < 50) {
            $('.header_inner').css("position", "relative");
            $('.header_inner').removeClass('animated fadeInDown');
        }// end if
    }// end if
});
