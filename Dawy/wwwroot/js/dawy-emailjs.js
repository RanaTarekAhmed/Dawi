// إرسال بريد عبر EmailJS من المتصفح باستخدام الإعدادات العامة في appsettings.json.
(function () {
    'use strict';

    function getConfig() {
        return window.dawyEmailConfig || {};
    }

    /**
     * يرسل رسالة عبر EmailJS.
     * @param {object} params معاملات القالب (to_email, from_name, message ...)
     * @param {string} [templateOverride] معرف قالب بديل
     * @returns {Promise<boolean>}
     */
    window.dawySendEmail = async function (params, templateOverride) {
        var config = getConfig();
        var templateId = templateOverride || config.templateId;

        if (!config.publicKey || !config.serviceId || !templateId) {
            console.warn('[Dawi] EmailJS غير مُهيأ بعد. املأ قسم EmailJs في appsettings.json. الرسالة محفوظة في قاعدة البيانات ولم تُرسل بالبريد.');
            return false;
        }

        if (!window.emailjs) {
            console.warn('[Dawi] لم يتم تحميل مكتبة EmailJS.');
            return false;
        }

        try {
            window.emailjs.init({ publicKey: config.publicKey });
            await window.emailjs.send(config.serviceId, templateId, params);
            return true;
        } catch (error) {
            console.warn('[Dawi] تعذر إرسال البريد عبر EmailJS.', error);
            return false;
        }
    };
})();
